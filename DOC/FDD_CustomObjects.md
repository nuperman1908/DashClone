# Feature Design Document — Object tùy biến của người chơi (Custom Objects)

> Tài liệu liên quan: [FDD_InGameLevelEditor.md](FDD_InGameLevelEditor.md) (mục 5.1 lưu trữ, 8 giới hạn, 9.2 gói zip, 9.3 nhạc), [FDD_GDObjectEditor.md](FDD_GDObjectEditor.md) (bản đồ `ObjectType`, `ParamSchema`), [TECH_PLAN.md](TECH_PLAN.md) (mục 2.1 phụ thuộc `Game → Core`).
> Trạng thái: **bản thiết kế, chưa làm**. Mục 14 liệt kê các điểm cần chốt.
> Quy ước nhãn **[V] / [D] / [T]** giữ nguyên như GDD mục 0. Mọi số **[T]** là giá trị khởi điểm, chỉnh khi playtest.

---

## 1. Tóm tắt

Cho người chơi tự tạo object của riêng mình trong editor, theo ba ý:

1. Object mới **dựa trên object đã có** (khối, dốc, gai, cưa, trang trí; pad / orb / portal để sau, xem Q2): thừa hưởng vai trò và hành vi của object gốc, chỉ đổi hình, hitbox và tham số mặc định.
2. **Hình lấy từ file PNG** của người chơi.
3. Dữ liệu object tùy biến **nằm trong level**. Lưu level là lưu cả object tùy biến; xuất level ra zip thì kèm luôn PNG và định nghĩa, máy nhận mở ra thấy đúng như máy gửi.

Cốt lõi của thiết kế: một object tùy biến là một **mẫu (template)** nằm trong level, trỏ tới một `ObjectType` gốc. `Core` không bao giờ biết PNG là gì. Lúc bake, mẫu được dịch ngược về loại gốc kèm hitbox đã chỉnh, nên mô phỏng, replay và `LevelHash` giữ nguyên tính tất định.

### 1.1 Mục tiêu

| # | Mục tiêu | Đo bằng |
|---|---|---|
| C1 | Người chơi tạo được object từ PNG, đặt vào level, chơi thử, trong game build | Test PlayMode: tạo mẫu, đặt, lưu, nạp lại, chơi |
| C2 | Object tùy biến **chơi đúng như object gốc** (cùng hành vi, cùng tick 240 Hz); chỉ hitbox chỉnh được | Test Core: level dùng mẫu và level dùng loại gốc cho cùng kết quả khi hitbox không đổi |
| C3 | Export → import ra level giống hệt (JSON) và PNG giống hệt (băm), kể cả khi máy nhận chưa từng thấy object đó | Test round-trip gói zip |
| C4 | PNG là dữ liệu **không tin cậy**: file độc không làm treo, tràn RAM hay ghi ra ngoài thư mục | Mục 9, test file độc |
| C5 | Không phá level cũ và không phá vòng chơi: level không dùng object tùy biến giữ nguyên định dạng, vẫn 0 byte GC khi chơi | Test tương thích ngược, `AllocationTests` |

### 1.2 Ngoài phạm vi (bản đầu)

- Hành vi mới do người chơi lập trình (script, logic riêng). Mẫu chỉ **tái sử dụng** hành vi có sẵn.
- Hoạt ảnh nhiều khung (sprite sheet), PNG động (APNG), SVG, định dạng ảnh khác PNG.
- Chia sẻ object lẻ giữa người chơi (thư viện online). Chỉ chia sẻ qua level.
- Object tùy biến thay được trigger, cột kết thúc, khối Zone, cặp Teleport (xem 3.2).
- Âm thanh riêng cho object.
- Tự nhận diện bản quyền của ảnh (chỉ cảnh báo, như nhạc ở FDD_InGameLevelEditor 9.3).

---

## 2. Hiện trạng và ràng buộc

Đã đọc trong code; những chỗ chưa xác nhận được ghi "cần xác nhận".

| Hiện trạng | Hệ quả cho thiết kế |
|---|---|
| `ObjectType` là enum `int`, giá trị số lưu trong `level.json`, không được đổi. Bảng tra kích thước 256 (`ObjectRegistry.BuildHandlers`: `new IInteractable[256]`, `ObjectVisuals`: `VisualDef[256]`) | ID object tùy biến phải **≤ 255** nếu muốn đi qua các bảng này. Dải còn trống lớn nhất là **140–199** (60 ID) |
| `LevelSerializer.ReadType` nhận số hoặc tên enum và **ném lỗi** nếu giá trị chưa định nghĩa | Phải khai báo dải 140–199 là hợp lệ (xem 4.2), nếu không level có object tùy biến sẽ không nạp được |
| `ObjectRegistry.CategoryOf / HitboxOf / HandlerOf` tra theo `ObjectType` | Thêm **một bước dịch** (`slot → loại gốc`) ở bake, không sửa từng hàm |
| `ObjectVisuals` dựng `VisualDef` bằng code, `SpriteFactory` nạp sprite cố định từ `Resources/Sprites/` và **ném lỗi** nếu thiếu | Sprite người chơi nạp lúc chạy từ file, đi qua bộ nạp riêng; không đụng `SpriteFactory` |
| `LevelData` đã có `ChannelColors`, `Editor`; `Clone` và `CopyMetaFrom` chép từng trường | Thêm trường mới phải sửa **cả hai** hàm này, nếu quên thì undo / duplicate làm mất mẫu |
| `LevelHash.Canonical` bỏ các trường chỉ dành cho editor, rồi băm SHA-256 | Phần mẫu ảnh hưởng mô phỏng (loại gốc, hitbox) phải vào băm; phần chỉ để nhìn (PNG, màu, kích thước hình) thì không, để đổi hình không làm mất huy hiệu "Đã xác minh" |
| `LevelPackage`: whitelist cứng `manifest.json`, `level.json`, `replay.json`, `music.*`; `MaxEntries = 8`; tổng giải nén 30 MB; đếm byte thực | Cần whitelist thêm tên PNG, nâng trần entry và tổng, thêm kiểm tra riêng cho PNG |
| `UserLevelStore`: ghi `.tmp` rồi đổi tên, tên file là GUID, nhạc đi theo mẫu **stage → commit**, `CleanOrphans`, `Duplicate`, `Import`, `Delete` | Sprite dùng đúng vòng đời của nhạc; không tạo cơ chế mới |
| `EditorPalette.Groups` là bảng tĩnh; `DisplayName` chỉ nhận `ObjectType` | Nhóm "Của tôi" và tên mẫu phụ thuộc level đang mở, nên cần bản có tham số `LevelData` |
| `ParamSchema.For(ObjectType)` cho schema theo loại | Inspector của object tùy biến dùng schema của loại gốc, không cần code mới |
| Culling theo commit `60d96bb` | **Cần xác nhận:** culling dựa vào hitbox hay vào bounds hình. Hình tùy biến có thể lớn hơn hitbox nhiều, nên bounds hình phải được tính (xem R2) |

---

## 3. Mô hình dữ liệu

### 3.1 Khái niệm

| Khái niệm | Nghĩa |
|---|---|
| **Slot** | Số thứ tự 0..59 của một mẫu trong một level. ID trong file là `140 + slot` |
| **Mẫu (`CustomObjectDef`)** | Định nghĩa một object tùy biến: tên, loại gốc, hình, hitbox, tham số mặc định |
| **Loại gốc (base)** | `ObjectType` mà mẫu thừa hưởng: danh mục, hành vi, schema tham số |
| **Thể hiện** | Một `LevelObject` có `Type = 140 + slot`; đặt, di chuyển, xoay, group, trigger... như object thường |

Slot là cục bộ trong level. Hai level có thể dùng cùng slot 0 cho hai mẫu khác nhau; vì vậy nhập level không bao giờ đụng ID (mục 8.3).

### 3.2 Loại gốc được phép

| Nhóm gốc | Cho phép | Hitbox chỉnh được | Ghi chú |
|---|---|---|---|
| Khối, slab, dốc (`Block`, `Slab`, `Slope`, `SlopeWide`) | Có | Có | Dốc xoay theo hình dốc, hitbox chỉ co giãn theo tỷ lệ |
| Gai, cưa (`Spike`, `SpikeSmall`, `Saw`) | Có | Có | Cưa là hình tròn: chỉ chỉnh bán kính |
| Trang trí (`Deco*`) | Có | Không (không có hitbox) | Giữ `color`, `z`, `spin` |
| Pad, orb (`Pad*`, `Orb*`) | **Không (bản đầu)**, cân nhắc ở K5 | Có | Hành vi sẽ giữ nguyên theo loại gốc. Hình không báo hiệu hành vi nên dễ gây hiểu nhầm khi chơi (Q2, đã chốt) |
| Portal đổi form / trạng thái / tốc độ | **Không (bản đầu)**, cân nhắc ở K5 | Có | Như trên. Cặp `PortalTeleportIn` / `Out` **không** bao giờ cho, vì cần ghép cặp theo vị trí |
| Xu (`CoinUser`) | Không (bản đầu) | | Xu có giới hạn 3 mỗi level và hiệu ứng nhặt riêng |
| Trigger, `FinishLine`, khối Zone (D/J/S/H/F), `CollisionBlock`, `ItemPickup`, `PortalTeleportOut` | **Không** | | Vô hình hoặc có logic ghép nối; mẫu của chúng chỉ đổi được "hình" mà hình thì không hiện khi chơi |

Mẫu **không** được trỏ tới mẫu khác (không lồng). Loại gốc luôn là một giá trị `ObjectType` thật, ngoài dải 140–199.

### 3.3 Cấu trúc mẫu

```
CustomObjectDef
  Slot        int      0..59
  Name        string   ≤ 24 ký tự, bỏ ký tự điều khiển (hiển thị trong palette)
  Base        ObjectType
  Sprite                (chỉ để nhìn, KHÔNG vào LevelHash)
    File      string   tên chuẩn "sprite_{slot}.png" do game sinh, không lấy từ người dùng
    Sha256    string   băm nội dung PNG
    Width, Height  int  điểm ảnh (đọc từ IHDR)
    SizeBlocks float   chiều rộng khi vẽ, đơn vị block; cao = rộng × Height/Width. 0.25..8 [T]
    OffsetX, OffsetY float  dịch hình so với tâm object, đơn vị block, ±2 [T]
    Tint      bool     true: nhân với màu kênh (channel/color) của object; false: giữ màu gốc của PNG
    Filter    point | bilinear
  Hitbox                (CÓ trong LevelHash)
    ScaleX, ScaleY  float  nhân với hitbox gốc, 0.25..3 [T]
    OffsetX, OffsetY float dịch tâm hitbox, ±1 block [T]
    (Base = Saw: chỉ dùng ScaleX làm bán kính)
  Params      dict       tham số mặc định, sao chép vào object lúc đặt (cùng khóa và miền với ParamSchema.For(Base))
```

Quy tắc về tham số mặc định: chỉ dùng **lúc đặt**. Sửa mẫu sau đó không đổi tham số của các thể hiện đã đặt (tránh việc sửa mẫu làm đổi hành vi hàng loạt âm thầm). Ngược lại, hình và hitbox đọc từ mẫu mỗi lần vẽ / bake, nên sửa mẫu đổi **ngay mọi thể hiện**.

### 3.4 Chỗ lưu trong `LevelData`

```
LevelData
  CustomObjects  List<CustomObjectDef>   (thứ tự theo Slot, không trùng Slot)
```

Thêm vào `Clone`, `CopyMetaFrom`, `LevelSerializer` (khối `customObjects`, theo mẫu khối `channels` và `editor`) và `LevelHash.Canonical` (chỉ phần mô phỏng, mục 6).

---

## 4. Cách thể hiện trong file level

### 4.1 Hai phương án tham chiếu

| | A. Dải ID cố định 140–199 ("slot") | B. ID chuỗi (`"c:tên"`) |
|---|---|---|
| Đọc / ghi | `id` vẫn là số nguyên như mọi object | `id` có thể là số hoặc chuỗi, serializer phải rẽ nhánh |
| Bảng tra 256 (registry, visuals) | Vừa nguyên, không đổi kiểu | Phải thêm bảng động song song |
| Số mẫu tối đa / level | 60 | Không giới hạn kỹ thuật |
| Game cũ đọc file mới | Báo "ID không hợp lệ" (hoặc từ chối theo version, xem 4.3) | Hỏng ở chỗ khó đoán hơn |
| Rủi ro | Hết slot nếu cần > 60 | Mở thêm đường cho chuỗi người dùng đi vào dữ liệu |

**Chọn A.** 60 mẫu mỗi level là đủ cho nhu cầu tự tạo; đổi lại không động tới kiểu dữ liệu `id` và không phải duy trì bảng tra thứ hai. Nếu sau này cần nhiều hơn thì nâng bằng cách mở thêm dải trong `ObjectType` (nhớ giới hạn 256 của bảng tra) hoặc chuyển sang B, vì định nghĩa mẫu nằm riêng nên đổi cách tham chiếu không phải viết lại mẫu.

### 4.2 Thay đổi `ObjectType` và serializer

- Thêm hằng `CustomFirst = 140`, `CustomLast = 199` (không thêm 60 tên enum). `ObjectRegistry.IsCustom(t)`.
- `LevelSerializer.ReadType`: số trong 140..199 hợp lệ; tên chuỗi không có dạng cho dải này.
- Sau khi đọc xong cả level, kiểm tra: mọi object có `Type` trong dải phải có mẫu cùng slot; ngược lại là lỗi nạp có thông báo rõ ("Object dùng mẫu #7 nhưng level không có định nghĩa").

### 4.3 Version

- `LevelData.FormatVersion` ghi **2 chỉ khi level có ít nhất một mẫu**; còn lại ghi 1 như cũ. Nhờ vậy level không dùng object tùy biến vẫn mở được bằng bản game cũ.
- Bản game cũ mở level version 2 sẽ gặp `LevelVersionException` (đã có) với thông báo "level được tạo bởi bản game mới hơn". Không để nó đọc dở rồi bỏ qua các object ID lạ.
- Game mới đọc được cả version 1 và 2.

### 4.4 Ví dụ

```json
{
  "formatVersion": 2,
  "name": "Dai bang",
  "customObjects": [
    {
      "slot": 0, "name": "Gai bang", "base": "SpikeSmall",
      "sprite": { "file": "sprite_0.png", "sha256": "9f2c…", "width": 64, "height": 64,
                  "sizeBlocks": 1.0, "offsetX": 0, "offsetY": 0, "tint": false, "filter": "point" },
      "hitbox": { "scaleX": 1.0, "scaleY": 0.8, "offsetX": 0, "offsetY": 0 },
      "params": {}
    }
  ],
  "objects": [ { "id": 140, "x": 12, "y": 0 } ]
}
```

---

## 5. Đường đi từ dữ liệu tới mô phỏng và hình vẽ

### 5.1 Core (mô phỏng, không có hình)

`LevelBaker` gặp object có `Type` trong 140..199:

1. Tra mẫu theo slot. Không có mẫu: lỗi bake (validator đã chặn từ trước, 7.1).
2. Ghi vào `BakedObject` **loại gốc** (`Base`) thay cho `Type`, kèm hitbox: `ObjectRegistry.HitboxOf(Base, cfg)` nhân `ScaleX/Y` và cộng `Offset`.
3. Lưu thêm chỉ số slot (chỉ để view đọc), không dùng trong mô phỏng.

Sau bước này `GameSimulation`, `CategoryOf`, `HandlerOf` và `Interactables` không cần biết có object tùy biến: chúng chỉ thấy khối, gai, pad... như thường. Đây là lý do C2 đúng gần như mặc định.

**Cần xác nhận khi làm C0:** baker và lưới không gian đang suy ra hitbox từ `HitboxOf(type)` ở chỗ nào, để chèn hệ số mà không thêm cấp phát trong vòng chơi.

### 5.2 Game (hình)

- Bộ nạp mới `CustomSpriteLoader` (Game): đọc `sprite_{slot}.png` từ nơi lưu (7.2), kiểm tra, `ImageConversion.LoadImage`, tạo `Texture2D` (RGBA32, không mipmap, `FilterMode` theo mẫu, `wrapMode = Clamp`), tạo `Sprite` với `pixelsPerUnit = Width / SizeBlocks`.
- `ObjectVisuals`: với `Type` trong 140..199 trả `VisualDef` dựng từ mẫu (sprite người chơi, thứ tự vẽ và lớp lấy theo loại gốc, tint theo `Tint`). Dùng đúng bảng 256 sẵn có; chỉ **nạp lại** các ô 140..199 mỗi lần mở level hoặc sửa mẫu.
- Sprite thiếu hoặc hỏng: dùng sprite thay thế (ô vuông caro tím đen) thay vì ném lỗi như `SpriteFactory.Load`. Level vẫn chơi được vì mô phỏng không phụ thuộc hình.
- Rời level: hủy `Texture2D` và `Sprite` đã tạo (như giải phóng `AudioClip` của nhạc người chơi).
- Bộ nhớ: tối đa 60 mẫu × 256×256×4 B ≈ 15 MB trong trường hợp xấu nhất [T]. Đo lại trên máy yếu.

### 5.3 Giữ 0 byte GC khi chơi

Mọi việc nạp, tạo texture, tạo `VisualDef` làm **lúc mở level**, không làm trong `Update`. Vòng chơi chỉ đọc `VisualDef` đã dựng. Thêm một level dùng 60 mẫu vào `AllocationTests`.

---

## 6. `LevelHash` và replay

`Canonical` thêm khối `customObjects` chỉ gồm các trường ảnh hưởng mô phỏng, sắp theo slot:

| Vào băm | Không vào băm |
|---|---|
| `slot`, `base`, `hitbox.*` | `name`, toàn bộ `sprite.*`, `params` mặc định |

`params` mặc định không vào băm vì chúng đã được sao chép vào từng `LevelObject.Params` lúc đặt, và `Params` của object **đã** nằm trong băm sẵn.

Hệ quả:

- Đổi hình, tên, màu, kích thước hiển thị: **không** làm mất huy hiệu "Đã xác minh", replay cũ vẫn khớp.
- Đổi loại gốc hoặc hitbox: băm đổi, huy hiệu về trạng thái chưa xác minh, giống sửa object thường.
- Level không có mẫu: `Canonical` không thêm gì, băm **giữ nguyên** như trước. Test tương thích: băm các level mẫu hiện có trước và sau thay đổi phải bằng nhau.

---

## 7. Lưu trữ

### 7.1 Kiểm tra (validator)

`LevelValidator` thêm luật (Lỗi = không cho lưu bản "sẵn sàng chơi"; Cảnh báo = vẫn cho lưu):

| Luật | Mức |
|---|---|
| Object dùng slot không có mẫu | Lỗi |
| Hai mẫu trùng slot; slot ngoài 0..59; quá 60 mẫu | Lỗi |
| `Base` không thuộc danh sách cho phép (3.2), hoặc là chính dải custom | Lỗi |
| Hitbox / kích thước / offset ngoài miền, `NaN`, `Infinity` | Lỗi |
| Tên mẫu rỗng hoặc quá 24 ký tự | Lỗi |
| `params` có khóa không thuộc schema của `Base` hoặc ngoài miền | Lỗi |
| Mẫu không có thể hiện nào | Cảnh báo ("mẫu #3 chưa dùng") |
| Thiếu file PNG của mẫu (lúc nạp từ đĩa / sau nhập) | Cảnh báo, dùng sprite thay thế |

### 7.2 Trong thư mục người dùng

Theo `UserLevelStore` (FDD_InGameLevelEditor 5.1): tên file do game sinh, người dùng không đặt được.

| Thứ | Vị trí |
|---|---|
| Định nghĩa mẫu | Nằm trong `{guid}.json` (khối `customObjects`) |
| PNG của mẫu | `{persistentDataPath}/UserLevels/{guid}.sprite_{slot}.png` |

- **Stage → commit** giống nhạc: chọn PNG xong thì ghi vào tên tạm (`.stage`); lúc **Lưu level** mới đổi sang tên chính. Autosave ghi level kèm khối `customObjects` và giữ nguyên file `.stage` để khôi phục sau khi thoát đột ngột.
- `Duplicate`: chép luôn các file `sprite_*.png`.
- `Delete`: xóa luôn các file `sprite_*.png` của level.
- `CleanOrphans`: xóa file `sprite_{slot}.png` mà level không còn mẫu cho slot đó (xóa mẫu rồi thoát giữa chừng).
- Ghi file: `.tmp` rồi đổi tên, như mọi file khác.

### 7.3 Sao chép mẫu giữa các level

Bản đầu: **không có thư viện chung**; mỗi level tự đủ. Muốn dùng lại mẫu ở level khác, người chơi dùng chức năng **"Lấy mẫu từ level khác"**: chọn một level của mình, chọn mẫu, game cấp **slot trống mới** trong level hiện tại và chép PNG. Cách này giữ nguyên tắc "mỗi level là một gói tự đủ" và tránh phụ thuộc chéo giữa các file khi xóa level. Thư viện chung chuyển sang giai đoạn sau (Q4).

---

## 8. Xuất / nhập gói zip

Mở rộng FDD_InGameLevelEditor 9.2. Không đổi các quy tắc cũ; chỉ thêm phần sprite.

### 8.1 Định dạng

| Entry | Bắt buộc | Nội dung |
|---|---|---|
| `manifest.json` | Có | Như cũ; `packageVersion` = **2** chỉ khi gói có sprite (còn không giữ 1), thêm `customObjects`: mảng `{ slot, file, sha256, bytes, width, height }` |
| `level.json` | Có | Như cũ, có khối `customObjects` (4.4) |
| `sprite_0.png` … `sprite_59.png` | Không | PNG gốc của từng mẫu, **không** chuyển mã. Lưu kiểu `Stored` (PNG đã nén sẵn) |
| `music.*`, `replay.json` | Không | Như cũ |

### 8.2 Xuất

1. Như 9.2 bước 1–2.
2. Với mỗi mẫu dùng trong level: lấy PNG từ nơi lưu (7.2). Thiếu file thì **cảnh báo và vẫn xuất** (gói sẽ không có sprite đó, máy nhận dùng sprite thay thế).
3. Mẫu không có thể hiện nào: hỏi "Bỏ mẫu chưa dùng khỏi gói?" (mặc định **giữ**, vì người chơi có thể muốn gửi cả bộ).
4. Ghi gói, **đọc lại thử** bằng `LevelPackage` mở gói, kiểm tra băm từng sprite (như bước 5 ở 9.2), rồi mới báo "Đã xuất".

### 8.3 Nhập

Chèn vào danh sách kiểm tra của 9.2, sau bước đọc `manifest.json` và `level.json`:

1. Whitelist thêm đúng mẫu tên `sprite_{n}.png` với `n` là 1–2 chữ số trong 0..59 (regex cố định, không cho tên khác).
2. Đếm byte thực khi đọc từng sprite, vượt trần thì dừng cả gói.
3. Mỗi sprite: kiểm tra chữ ký PNG, **đọc IHDR rồi mới giải mã** (mục 9), băm khớp `manifest`.
4. Mọi mẫu trong `level.json` phải có sprite trong gói, hoặc nằm trong danh sách "thiếu" của manifest. Sprite không có mẫu tương ứng: bỏ qua và đếm.
5. `LevelValidator` chạy luật mục 7.1.
6. Hiện màn xem trước kèm "Dùng N object tùy biến".
7. Ghi theo thứ tự: nhạc, sprite (đúng tên `{guid mới}.sprite_{slot}.png`), level, replay, rồi `index.json` cuối.

Level nhập vào có GUID mới và slot giữ nguyên như trong file; vì slot là cục bộ trong level nên **không có xung đột ID** khi nhập. Quy tắc trùng `levelId` giữ như cũ.

### 8.4 Thay đổi hằng số của gói

| Hằng | Cũ | Mới [T] | Lý do |
|---|---|---|---|
| `MaxEntries` | 8 | 8 + 60 = **68** (đặt 72) | Thêm tối đa 60 sprite |
| Tổng giải nén | 30 MB | **40 MB** | Thêm tối đa 8 MB sprite (9) |
| Kích thước file zip | 25 MB | **35 MB** | Như trên |
| Trần mỗi sprite | | 256 KB | Mục 9 |
| Trần tổng sprite / level | | 8 MB | Mục 9 |

---

## 9. Giới hạn và an toàn dữ liệu

PNG từ người khác là dữ liệu **không tin cậy**; bộ giải mã ảnh của Unity là bề mặt tấn công và là chỗ dễ tốn RAM.

| Giới hạn | Giá trị [T] | Lý do |
|---|---|---|
| Định dạng | Chỉ PNG, nhận theo **chữ ký 8 byte** (`89 50 4E 47 0D 0A 1A 0A`), bỏ qua đuôi file | Đuôi có thể giả |
| Kích thước file PNG | ≤ **256 KB** | Chặn file khổng lồ trước khi giải mã |
| Kích thước ảnh | 8×8 … **256×256** điểm ảnh | Đủ cho object; 256×256×4 B = 256 KB mỗi texture |
| Đọc kích thước | Đọc `width`, `height` từ chunk **IHDR** (byte 16–23) **trước khi** gọi bộ giải mã; vượt trần thì từ chối | Chặn "decompression bomb": PNG vài KB nhưng giải ra hàng gigapixel |
| Giải mã thử | Bọc `try/catch`; thất bại (hoặc kích thước thực ≠ IHDR) thì từ chối | PNG hỏng không được làm sập game |
| Số mẫu / level | 60 (cứng theo dải ID) | Mục 4.1 |
| Tổng sprite / level | ≤ **8 MB** | Mục 8.4 |
| Tên mẫu | ≤ 24 ký tự, bỏ ký tự điều khiển | Hiển thị |
| Tên file sprite | Chỉ do game dựng từ GUID và slot; **không** dùng tên trong zip hay tên người chọn để ghi | Chặn zip-slip và path traversal (như 8, FDD_InGameLevelEditor) |
| Giá trị số trong mẫu | Kẹp vào miền ở 3.3; từ chối `NaN`, `Infinity` | Số lạ làm hỏng SAT, lưới, camera |
| Kích thước hình vẽ | `SizeBlocks` ≤ 8 | Tránh một object che cả màn hình |

Quyết định: **không chuyển mã lại PNG** khi nhập (chép nguyên file như nhạc), nên metadata PNG (chunk phụ) còn nguyên. Rủi ro này được giảm bằng chặn kích thước và giải mã thử; có thể đổi sang "giải mã rồi mã hóa lại" để loại chunk lạ nếu Q5 chọn vậy (đánh đổi: băm đổi, phải lưu băm sau chuyển mã).

---

## 10. Giao diện editor

Dựng trên editor trong game đã có (E0–E11), gọi `EditorPalette`, `EditorInspector`, `ParamSchema`, `EditCommand`.

### 10.1 Palette

- Thêm nhóm **"Của tôi"** vào cuối `EditorPalette.Groups`, chỉ hiện khi level có mẫu hoặc người chơi bấm "+".
- Mỗi ô: hình thu nhỏ của PNG + tên mẫu. Bấm chọn làm cọ như object thường.
- Ô cuối là **"+ Tạo object"**.
- `EditorPalette.DisplayName` và `Search` có bản nhận `LevelData` để trả tên mẫu; tìm kiếm F3 khớp tên mẫu.

### 10.2 Hộp thoại tạo / sửa mẫu

```
┌ Tạo object ─────────────────────────────────────────┐
│ Tên:        [ Gai băng            ]                 │
│ Dựa trên:   [ SpikeSmall  ▼ ]  (danh sách 3.2)      │
│ Hình PNG:   [ Chọn file… ]  ice.png  64×64  12 KB   │
│ ┌ Xem trước ──────────┐  Kích thước (block): [1.00] │
│ │  (hình + hitbox mờ) │  Dịch hình  X[0] Y[0]       │
│ └─────────────────────┘  Hitbox  Rộng[1.0] Cao[0.8] │
│                          Dịch hitbox X[0] Y[0]      │
│ [x] Nhân màu kênh   Lọc: (•)Pixel ( )Mịn            │
│ Tham số mặc định: (tự dựng từ ParamSchema.For(base))│
│                            [ Hủy ]  [ Lưu mẫu ]     │
└─────────────────────────────────────────────────────┘
```

- **Chọn PNG** dùng `FilePicker` đã có (hộp thoại hệ điều hành, dự phòng là trình duyệt file trong `persistentDataPath/Imports`). Kiểm tra 9 ngay khi chọn; lỗi thì báo lý do cụ thể ("ảnh 1024×1024 vượt 256×256").
- Khi đổi **Dựa trên**: tham số mặc định đặt lại theo schema loại mới; hitbox đặt về 1.0 / 0.
- Xem trước vẽ hitbox mờ đè lên hình để người chơi căn chỉnh. Giai đoạn sau có nút **"Tự lấy hitbox từ hình"** (hộp bao các điểm ảnh không trong suốt, hàm thuần trong Core để test).
- Hình đặt mặc định: vừa khít ô 1×1 giữ tỷ lệ; với gai thì căn đáy.

### 10.3 Sửa, nhân bản, xóa

- Chuột phải ô trong palette: **Sửa**, **Nhân bản** (slot mới, chép PNG), **Đổi PNG**, **Xóa**.
- **Xóa** mẫu đang có thể hiện: hỏi, ba lựa chọn: *Thay bằng loại gốc* (đổi `Type` các thể hiện về `Base`, giữ vị trí), *Xóa cả các thể hiện*, *Hủy*. Mẫu chưa dùng xóa thẳng.
- **Inspector** cho object tùy biến: dòng "Mẫu: Gai băng (gốc: SpikeSmall)" + nút **Sửa mẫu**, còn lại là các tham số của loại gốc (schema tự dựng).
- Sửa hitbox hoặc loại gốc của mẫu đang dùng: hiện nhắc "Thay đổi này làm mất trạng thái Đã xác minh".

### 10.4 Undo

Tạo, sửa, đổi PNG, xóa mẫu đều là `EditCommand` (có `Do` / `Undo`, gộp `Batch` khi kéo ô số). Lệnh giữ **byte PNG** (≤ 256 KB) để hoàn tác việc đổi / xóa; tính vào hạn mức bộ nhớ của `EditHistory` (200 lệnh hoặc 20 MB). Xóa mẫu kèm thay thế các thể hiện là một lệnh `Batch` duy nhất.

---

## 11. Kiến trúc

```
Core/Level/
  CustomObjectDef         dữ liệu mẫu (thuần, không UnityEngine)
  ObjectType / Registry   CustomFirst/Last, IsCustom, bước dịch slot → Base khi bake
  LevelData / Serializer  trường CustomObjects, khối "customObjects", FormatVersion 2 khi có mẫu
  LevelHash               khối customObjects (chỉ phần mô phỏng)
  LevelValidator          luật 7.1
Core/Editing/
  PngInfo                 đọc chữ ký, IHDR, tính hợp lệ của PNG từ byte[] (thuần, test được)
  CustomObjectCommands    Add / Edit / Replace / Remove mẫu, Batch xóa-thay-thế
  LevelPackage            whitelist sprite_*.png, trần mới, kiểm tra PngInfo, ghi manifest.customObjects
  UserLevelStore          StageSprite / CommitSprite / ResolveSprite, Duplicate, Delete, CleanOrphans
Game/
  Views/CustomSpriteLoader   PNG → Texture2D → Sprite, cache, giải phóng, sprite thay thế
  Views/ObjectVisuals        ô 140..199 dựng từ mẫu
  Editor/CustomObjectDialog  hộp thoại 10.2
  Editor/EditorPaletteView   nhóm "Của tôi"
```

Phụ thuộc vẫn `Game → Core`. `PngInfo` ở Core nên kiểm tra PNG (chữ ký, kích thước, trần) chạy được bằng `dotnet test` mà không cần Unity; chỉ bước **giải mã** thật nằm ở Game.

---

## 12. Kiểm thử

**Core (dotnet):**

1. Serializer: round-trip level có mẫu cho `ToJson` giống hệt; level không có mẫu vẫn `FormatVersion` 1, JSON không đổi.
2. `ReadType`: nhận 140..199; vẫn từ chối 133–139 và 210+; object dùng slot không có mẫu thì lỗi có thông báo.
3. Baker: object tùy biến `Base = Block, Scale 1.0` cho kết quả mô phỏng **giống hệt** object `Block` (so snapshot `PlayerState` từng tick); đổi `ScaleY` của hitbox thì kết quả đổi đúng như mong đợi.
4. Hash: đổi `sprite.*`, `name`, `params` mặc định **không** đổi băm; đổi `base`, `hitbox` thì đổi; level không có mẫu có băm bằng băm trước thay đổi (so với level mẫu hiện có).
5. Validator: từng luật ở 7.1.
6. `PngInfo`: chữ ký sai, IHDR cắt cụt, kích thước vượt trần, 0×0, PNG hợp lệ nhỏ nhất.
7. `LevelPackage`: round-trip có sprite; thiếu sprite so với mẫu; sprite thừa; tên `sprite_99.png`, `sprite_0.png.exe`, `../sprite_0.png`, đường dẫn tuyệt đối đều bị bỏ; sprite vượt trần byte thực (header nói dối); số entry vượt trần; băm sai.
8. `UserLevelStore`: stage → commit; ngắt giữa chừng rồi `CleanOrphans`; `Duplicate` chép sprite; `Delete` xóa sprite.
9. Undo: sau N thao tác ngẫu nhiên trên mẫu (thêm, sửa, đổi PNG, xóa-thay-thế) rồi undo hết thì `ToJson` và bộ byte PNG trở về như ban đầu.

**Unity (EditMode / PlayMode):**

10. `CustomSpriteLoader`: PNG hợp lệ ra `Sprite` đúng `pixelsPerUnit`; PNG hỏng ra sprite thay thế, không ném lỗi; hủy texture khi rời level (không rò `Texture2D`).
11. `AllocationTests`: level 60 mẫu, 20.000 object, vòng chơi 0 byte GC.
12. PlayMode: tạo mẫu từ PNG → đặt → lưu → thoát → mở → chơi; xuất → xóa → nhập → chơi.

---

## 13. Lộ trình

| Mốc | Nội dung | Phụ thuộc |
|---|---|---|
| **K0** | Core: `CustomObjectDef`, `ObjectType` (dải custom), serializer, version 2, `Clone`/`CopyMetaFrom`, baker dịch slot → gốc, hash, validator, test 1–5 | |
| **K1** | `PngInfo`, `LevelPackage` (whitelist, trần, manifest), `UserLevelStore` (stage/commit/dọn), test 6–8 | K0 |
| **K2** | Game: `CustomSpriteLoader`, `ObjectVisuals` ô 140..199, sprite thay thế, culling theo bounds hình, test 10–11 | K0 |
| **K3** | Editor: nhóm "Của tôi", hộp thoại tạo / sửa, inspector, lệnh undo, xóa-thay-thế, test 9 | K1, K2 |
| **K4** | Xuất / nhập trong UI: màn xem trước có số mẫu, thông báo thiếu sprite, test 12 | K1, K3 |
| **K5** | Hoàn thiện: "Tự lấy hitbox từ hình", "Lấy mẫu từ level khác", cân nhắc cho phép pad / orb / portal làm loại gốc (Q2) và thư viện chung (Q4) | K3 |

Thứ tự làm: K0 → K1 đã đủ để xuất / nhập bằng tay (sửa JSON) và kiểm chứng độ an toàn trước khi có giao diện.

---

## 14. Rủi ro và câu hỏi mở

### 14.1 Rủi ro

| # | Rủi ro | Giảm thiểu |
|---|---|---|
| R1 | Quên cập nhật `Clone` / `CopyMetaFrom` làm mất mẫu khi undo, duplicate, playtest | Test round-trip qua `Clone` và `CopyMetaFrom` (test 1, 9) |
| R2 | Culling hiện dùng hitbox: hình tùy biến lớn hơn hitbox bị cắt sớm ở mép màn hình | Tính bounds hình vào culling, trần `SizeBlocks` ≤ 8; cần xác nhận cách làm ở commit `60d96bb` (K2) |
| R3 | Bộ giải mã PNG của Unity gặp file độc | Chặn IHDR trước khi giải mã, trần 256 KB / 256×256, `try/catch`; không dùng tên / đường dẫn của người dùng |
| R4 | Sửa hitbox mẫu đã dùng làm đổi mô phỏng của cả level, người chơi không để ý | Nhắc trong hộp thoại và mất huy hiệu xác minh (10.3, 6) |
| R5 | Hitbox tùy ý biến một "gai nhỏ" thành "gai vô hình": hình và hitbox lệch nhau gây khó chịu khi chơi level của người khác | Hiện hitbox khi chơi thử (đã có lớp phủ hitbox trong editor); giới hạn hệ số 0.25–3; chấp nhận như một lựa chọn thiết kế của tác giả level |
| R6 | Bản game cũ nhận level version 2 | Báo lỗi version rõ ràng (4.3); level không dùng mẫu giữ version 1 |
| R7 | 60 slot không đủ | Mục 4.1: mở thêm dải hoặc chuyển ID chuỗi; định nghĩa mẫu tách riêng nên chuyển được |
| R8 | RAM texture trên máy yếu | Trần 256×256 và 60 mẫu; hủy texture khi rời level; đo ở K2 |
| R9 | Ảnh có bản quyền | Chỉ cảnh báo khi chọn PNG và khi xuất, như nhạc |

### 14.2 Quyết định đã chốt (2026-10-29)

| # | Câu hỏi | Quyết định |
|---|---|---|
| Q1 | Số mẫu tối đa mỗi level | **60** (dải 140–199). Thiếu thì mở rộng theo R7 |
| Q2 | Có cho đổi hình pad, orb, portal không | **Không ở bản đầu**: chỉ khối, slab, dốc, gai, cưa, trang trí. Xét lại ở K5 nếu có nhu cầu |
| Q3 | Chỉnh hitbox (scale + offset) | **Cho chỉnh**, kẹp 0.25–3; xem R4, R5 |
| Q4 | Thư viện mẫu dùng chung giữa các level | **Không**; dùng "Lấy mẫu từ level khác" (7.3), thư viện chung để sau |
| Q5 | Chép PNG nguyên bản hay mã hóa lại khi nhập | **Nguyên bản** (đơn giản, băm ổn định), dựa vào các chặn ở mục 9 |
| Q6 | Giới hạn PNG | **256 KB và 256×256**; nâng sau nếu playtest thấy hình bị mờ |
| Q7 | Mẫu chưa dùng khi xuất | **Giữ** (hỏi mỗi lần xuất, mặc định giữ) |
| Q8 | Cho đổi `Tint` | **Cho đổi**, mặc định tắt |

Các điểm còn cần xác nhận trong code, không phải quyết định thiết kế: nơi baker và lưới lấy hitbox (K0) và cách culling của `60d96bb` tính bounds (R2, K2).
