# Feature Design Document — Level Editor trong game

> Tài liệu liên quan: [GDD.md](GDD.md) (mục 6 "Level Editor", mục 8 "Level"), [TECH_PLAN.md](TECH_PLAN.md) (mục 6, M8), [IMPLEMENTATION.md](IMPLEMENTATION.md) (mục 6: "chưa có editor trong game").
> Trạng thái: **đã làm E0–E11** (xem mục 11, IMPLEMENTATION 8.5 và 8.6). Câu hỏi mục 13 đã chốt theo đề xuất. Mục 14 đối chiếu với editor của Geometry Dash và là nguồn của F19–F27.
> Quy ước nhãn **[V] / [D] / [T]** giữ nguyên như GDD mục 0. Mọi số **[T]** là giá trị khởi điểm, chỉnh khi playtest.

---

## 1. Tóm tắt

Cho người chơi tự tạo, thử, lưu và chơi level của riêng mình ngay trong game build (PC trước, mobile sau), không cần Unity Editor.

Hiện tại `LevelEditorWindow` chỉ chạy trong Unity Editor (`EditorWindow` + `Handles`), lưu vào `Assets/_Project/Data/Levels`. Nút "Level Editor" trong menu game chỉ gọi `GameApp.OpenLevelEditorHook`, mà hook này chỉ được gắn khi chạy trong Editor. Tính năng này thay phần đó bằng một editor chạy ở runtime.

### 1.1 Mục tiêu

| # | Mục tiêu | Đo bằng |
|---|---|---|
| G1 | Người chơi dựng được một level hoàn chỉnh (có cột kết thúc) trong game build, không dùng công cụ ngoài | Test PlayMode: tạo, lưu, nạp lại, chơi thắng |
| G2 | Level người chơi tạo ra chơi **đúng như lúc thử** (cùng Core, cùng tick 240 Hz) | Replay của lượt thử thắng được Core chạy lại ra cùng kết quả |
| G3 | Không làm hỏng level đã lưu, kể cả khi thoát đột ngột | Ghi tạm rồi đổi tên; test cắt ngang lúc ghi |
| G4 | Không làm hỏng vòng chơi: vẫn 0 byte GC trong khi **chơi** | `AllocationTests` chạy thêm với một level người dùng cỡ lớn |
| G5 | Thao tác được bằng chuột + bàn phím, và có đường đi rõ cho cảm ứng | Mục 6 |
| G6 | Người chơi chèn nhạc của riêng mình vào level, và chia sẻ level bằng **một file zip** (JSON + nhạc) mà máy khác nhập lại được | Test: export → import cho `ToJson` giống hệt và băm nhạc giống hệt; chơi lại ra cùng kết quả |

### 1.2 Ngoài phạm vi (bản đầu)

- Chia sẻ online, tài khoản, xếp hạng, tìm level của người khác (GDD 1.1 đã loại).
- Trigger ngoài 7 loại đã có (Move, Toggle, Spawn, Color, Alpha, Pulse, Camera).
- Platformer mode, Jetpack, Force block, object tùy biến (art do người chơi tải lên; thiết kế riêng ở `FDD_CustomObjects.md`).
- Tự nhận diện bản quyền của nhạc người chơi chèn vào (chỉ cảnh báo, xem 9.3).
- Mã hóa lại / chuyển định dạng nhạc, chỉnh sửa âm thanh trong game (cắt, EQ). Nhạc được chép nguyên file.
- Cộng tác nhiều người cùng sửa một level.

---

## 2. Hiện trạng và ràng buộc

Những điều dưới đây quyết định thiết kế; đã kiểm tra trong code.

| Hiện trạng | Hệ quả cho thiết kế |
|---|---|
| `Core` là C# thuần, tất định, có `LevelData`, `LevelSerializer`, `LevelBaker`, `LevelValidator`, `LevelSolver`, `ObjectRegistry` | Toàn bộ logic dữ liệu của editor đặt trong `Core` để test bằng `dotnet test` (≈0.2 s). Không viết lại bake, validate, solve |
| `LevelView` có pool renderer, `ObjectVisuals` sinh sprite bằng code | Editor tái dùng đúng bộ vẽ này để "thấy gì thì chơi nấy". Thêm lớp phủ cho thứ ẩn (trigger, khối D/J/S/H/F) |
| Logic editor (đặt, xóa, snap, chọn, undo, tham số mặc định, trợ giúp tham số) nằm hết trong `LevelEditorWindow.cs` (UI Toolkit + Handles) | Phải **tách** ra một model dùng chung, rồi để cả cửa sổ Editor lẫn editor trong game gọi vào. Nếu không sẽ có hai bản logic lệch nhau |
| Undo hiện là chụp cả level thành JSON, tối đa 100 bản (`MaxUndo`) | Chấp nhận được với level nhỏ. Với level hàng chục nghìn object thì chậm và tốn RAM, nên đổi sang undo theo lệnh (mục 5.3) |
| Nút trái chuột / chạm vừa là nút nhảy vừa là công cụ đặt object | Editor cần bộ định tuyến input riêng, không đi qua `InputReader` của chế độ chơi (mục 6.2) |
| Level lưu trong `Assets/...` (chỉ có ở Editor), `LevelCatalog` chứa `TextAsset` | Level người chơi lưu ở `Application.persistentDataPath`, menu gộp hai nguồn (mục 5.1) |
| Nhạc nạp bằng `Resources.Load<AudioClip>` theo `LevelData.Song`, rồi `PrepareMusic(bpm, name, song, songOffset)`; `SongOffset` đã có trong `LevelData`. `Resources` chỉ có lúc build | Nhạc người chơi nằm ngoài `Resources`, nạp lúc chạy từ file (mục 9.3). `LevelData.Song` cần phân biệt "nhạc đi kèm game" và "nhạc người chơi". Âm thanh chạy theo đồng hồ vật lý nên **nhạc không ảnh hưởng mô phỏng và replay** |
| `LevelSolver` tìm kiếm theo chiều sâu, tối đa 1.000.000 nút, chạy đồng bộ | Không gọi thẳng trên main thread trong game. Chạy chia lát theo frame, có nút hủy (mục 7.2) |
| `LevelValidator` đã báo: thiếu tên, object dưới sàn, trùng vị trí, xoay dốc sai, trigger trỏ group rỗng, thiếu hoặc thừa `FinishLine` | Dùng nguyên, bổ sung giới hạn dành cho level người dùng (mục 8) |
| Lỗi mở: bấm chuột không làm cube nhảy ở một số trường hợp (ghi trong ghi chú dự án 2026-10-19) | Bộ định tuyến input của editor đi qua cùng đường raycast UI. E0–E3 đã làm xong phần lọc input (có test); còn chờ người dùng thử tay để chốt |

---

## 3. Người dùng và tình huống

| Người dùng | Cần gì | Ví dụ |
|---|---|---|
| Người chơi thường | Đặt block, gai, portal đơn giản, thử ngay, lưu | "Làm một đoạn nhảy bốn gai rồi chơi thử" |
| Người chơi sáng tạo | Đủ 8 form, orb, pad, trigger, nhạc, màu | "Làm đoạn ship có cổng mở bằng Move" |
| Người xem level của bạn | Nhận một file, nhập, chơi (có cả nhạc) | "Gửi file `.zip` qua chat" (mục 9.2) |

Luồng chính:

```
Menu → Level của tôi → [Mới | Mở | Sao chép | Xóa | Nhập zip | Xuất zip]
                     → Editor → Chơi thử → (chết: quay lại editor tại vị trí cũ) → Lưu
                     → Chơi thắng ở chế độ thường → Level được đánh dấu "Đã xác minh"
```

---

## 4. Chức năng

### 4.1 Danh sách chức năng

| Mã | Chức năng | Ưu tiên |
|---|---|---|
| F1 | Màn **Level của tôi**: liệt kê, tạo mới, mở, đổi tên, nhân bản, xóa (có xác nhận), nhập/xuất file | Bắt buộc |
| F2 | Canvas chỉnh sửa: lưới, đặt, xóa, chọn, kéo, xoay, lật, scale, snap 1 / 0.5 / 0.25 block | Bắt buộc |
| F3 | Palette theo nhóm, lấy từ `ObjectRegistry`, có ô tìm kiếm | Bắt buộc |
| F4 | Chọn nhiều (kéo khung), di chuyển, xóa, sao chép, dán, lật cả nhóm | Bắt buộc |
| F5 | Undo / Redo theo lệnh | Bắt buộc |
| F6 | Camera tự do: kéo, zoom; nhảy tới đầu / cuối / vị trí thử gần nhất | Bắt buộc |
| F7 | Chơi thử: từ đầu, từ vị trí đặt (kể cả khi chọn "Test từ đây"), có Practice; chết thì về editor đúng chỗ | Bắt buộc |
| F8 | Bảng **Thông tin level**: tên, tác giả, màu nền, màu sàn, tốc độ đầu, form đầu, mini, trọng lực đảo, BPM, nhạc, lệch nhạc | Bắt buộc |
| F9 | Inspector theo kiểu cho từng object: ô nhập có kiểu thay cho chuỗi `khóa=giá trị;` | Bắt buộc |
| F10 | Group ID: gán, đổi màu hiển thị theo group, đường nối trigger → group đích, cảnh báo group rỗng | Bắt buộc |
| F11 | Lớp hiển thị: hitbox, khối ẩn, trigger, lưới, đường x của trigger | Bắt buộc |
| F12 | Kiểm tra hợp lệ hiển thị thành danh sách, bấm vào lỗi thì camera nhảy tới object lỗi | Bắt buộc |
| F13 | Tự lưu (autosave) và khôi phục sau khi thoát đột ngột | Bắt buộc |
| F14 | **Xác minh** level bằng cách người tạo tự thắng, lưu replay kèm level | Nên có |
| F15 | Bộ giải tự động (đã có trong Core) chạy nền, báo "có đường thắng" hoặc "không tìm thấy" | Nên có |
| F16 | **Xuất** level ra một file zip (`level.json` + nhạc + manifest), **nhập** file zip đó lại; xử lý trùng, kiểm tra an toàn (mục 9.2) | Bắt buộc |
| F17 | **Chèn nhạc tùy chọn** của người chơi: chọn file, kiểm tra, nghe thử, chỉnh BPM / lệch nhạc có dạng sóng, gỡ nhạc (mục 9.3) | Bắt buộc |
| F18 | Mẫu level (template) khởi đầu: trống, dành cho ship, dành cho wave | Sau |
| F19 | **Bảng Chỉnh** cho vùng chọn: nút nhích 0,25 / 0,5 / 1 / 5 block, xoay 90° / 45° / góc tự do, lật, scale (14.2) | Bắt buộc |
| F20 | **Lấy mẫu cọ** từ object đang trỏ; chọn tất cả cùng loại; chọn tất cả bên trái / bên phải con trỏ; nhân đôi (Ctrl+D) | Nên có |
| F21 | **Dán có ánh xạ Group ID**: dán cụm trigger + object đích thì nhóm được cấp ID trống nhỏ nhất, trigger trỏ đúng nhóm mới (14.3) | Bắt buộc |
| F22 | **Vị trí camera đã lưu** (Ctrl+0–9 lưu, Alt+0–9 gọi), thanh trượt kéo nhanh dọc level, nút zoom | Nên có |
| F23 | **Tùy chọn chơi thử**: phát nhạc, bất tử (không xác minh được), hiện điểm bấm, ẩn đường đi, ẩn lưới / UI; **điểm xuất phát** đặt trong level (14.4) | Nên có |
| F24 | **Phát nhạc theo camera** và **vạch hướng dẫn nhịp** do người chơi gõ trong lúc nghe (14.5) | Nên có |
| F25 | **Lớp chỉnh sửa** (editor layer): gán số lớp cho object, khóa / ẩn lớp, chọn trong một lớp (14.6) | Sau |
| F26 | **Bảng phím** trong menu tạm dừng và **cài đặt editor**: lưới, lưới nằm trên, nền đen, giới hạn undo, thông tin object | Nên có |
| F27 | **Công tắc Swipe** cho cảm ứng: bật thì kéo ngón là vẽ / chọn khung, tắt thì kéo là di chuyển camera (14.7) | Bắt buộc ở E8 |

### 4.2 Công cụ

| Công cụ | PC | Cảm ứng |
|---|---|---|
| **Đặt** | Chuột trái, kéo để vẽ liên tục | Chạm một ngón, kéo để vẽ |
| **Xóa** | Chuột phải, hoặc giữ Shift + chuột trái, hoặc công cụ Xóa | Công cụ Xóa |
| **Chọn** | Chuột trái, kéo khung để chọn nhiều | Công cụ Chọn, chạm hoặc kéo khung |
| **Di chuyển camera** | Chuột giữa kéo, hoặc giữ Space + kéo; phím mũi tên | Hai ngón kéo |
| **Zoom** | Lăn chuột | Hai ngón chụm |
| **Xoay 90°** | R | Nút trên thanh công cụ |
| **Lật X / Lật Y** | F / G | Nút trên thanh công cụ |
| **Undo / Redo** | Ctrl+Z / Ctrl+Shift+Z (hoặc Ctrl+Y) | Hai nút trên thanh công cụ |
| **Chơi thử** | Enter (từ đầu), Shift+Enter (từ camera) | Hai nút |
| **Sao chép / Dán / Xóa** | Ctrl+C / Ctrl+V / Delete | Nút trong menu ngữ cảnh |

Phím tắt đã làm ở E3 (R xoay, F/G lật, Q/E đổi cọ, N đổi snap, 1/2/3 chọn công cụ, Home/End, Ctrl+Z/Y/C/X/V/A/S) **giữ nguyên**; các phím GD dùng khác với chúng không được chép lại (14.8). Phím mới cho F19–F26 nằm ở 14.8.

Quy tắc đặt object giữ nguyên với `LevelEditorWindow` hiện tại để level cũ và mới tương thích:

- Snap ≥ 1: tâm ô (x.5, y.5), y không dưới 0.5. Snap nhỏ hơn: làm tròn theo bước, y không dưới 0.
- Không đặt hai object cùng loại ở cùng vị trí (bỏ qua lần đặt thứ hai).
- `FinishLine` chỉ có một: đặt cái mới thì xóa cái cũ, x làm tròn nguyên, y = 0.
- Chỉ đặt trong khoảng `0 ≤ x ≤` giới hạn chiều dài của level người dùng (mục 8).

### 4.3 Hành vi chi tiết cần chốt

| Tình huống | Hành vi |
|---|---|
| Đặt object khi đang xoay / lật | Dùng giá trị xoay, lật, scale hiện hành của "cọ" (giống Editor hiện tại), hiện bản mờ 45% dưới con trỏ |
| Đặt dốc (`Slope`, `SlopeWide`) với góc khác 0° / 180° | Tự quy về flipX / flipY, không cho góc lạ (validator hiện báo lỗi) |
| Chọn nhiều rồi xoay | Xoay quanh tâm khung chọn, mỗi object cộng thêm góc |
| Kéo object | Snap theo bước hiện tại; thả thì ghi **một** lệnh undo cho cả lần kéo |
| Trigger | Vẽ đường dọc tại x của nó; chọn thì nối nét đứt tới mọi object trong group đích |
| Hai object chồng nhau ở snap nhỏ | Chọn object trên cùng (thứ tự thêm sau cùng), nhấn lại để chọn cái bên dưới |
| Đóng editor khi có thay đổi chưa lưu | Hỏi: Lưu / Bỏ / Hủy. Autosave vẫn giữ bản gần nhất |

---

## 5. Kiến trúc

### 5.1 Lưu trữ

| Thứ | Vị trí | Ghi chú |
|---|---|---|
| Level người dùng | `{persistentDataPath}/UserLevels/{guid}.json` | Cùng schema `LevelSerializer` (GDD 8.2). Tên file là GUID, tên hiển thị nằm trong JSON |
| Replay xác minh | `{persistentDataPath}/UserLevels/{guid}.replay.json` | Cùng định dạng `Replay` hiện có |
| Nhạc người chơi | `{persistentDataPath}/UserLevels/{guid}.music.{ogg\|mp3\|wav}` | Chép **nguyên file**, không mã hóa lại. Đuôi do game quyết theo nội dung (magic bytes), không theo tên file gốc. Xóa hoặc nhân bản level thì xóa / chép luôn file nhạc |
| Gói xuất | `{persistentDataPath}/Exports/{tên-an-toàn}.zip` hoặc nơi người chơi chọn | Tạo lúc xuất, không giữ lại sau khi nhập |
| Siêu dữ liệu | `{persistentDataPath}/UserLevels/index.json` | Danh sách, thời điểm sửa, trạng thái xác minh, % cao nhất. Mất file này thì dựng lại bằng cách quét thư mục |
| Autosave | `{guid}.autosave.json` | Ghi mỗi **30 s** [T] khi có thay đổi, xóa khi lưu thành công |
| Level đi kèm game | `LevelCatalog` (không đổi) | Chỉ đọc, người chơi không sửa được. Có nút "Sao chép để sửa" |

Ghi file an toàn: ghi ra `*.tmp`, `Flush`, rồi `File.Replace` / `File.Move`. Không ghi đè trực tiếp.

`LevelData.FormatVersion` hiện là 1 và `LevelSerializer` chưa có đường nâng cấp. Tính năng này cần thêm: **đọc được mọi version cũ**, **từ chối file có version lớn hơn** bằng thông báo rõ thay vì nạp sai.

Cần thêm vào `LevelData`: `Author` (string), `Id` (guid), `CreatedUtc`, `ModifiedUtc`. Trường thiếu thì lấy giá trị mặc định để level hiện có vẫn đọc được.

### 5.2 Tách lớp

```
Core/Editing/                     (C# thuần, test bằng dotnet)
  LevelEditModel     giữ LevelData đang sửa, chọn, cọ, snap; API: Place, Erase, Move, Rotate, Flip, Paste...
  EditCommand        lệnh đảo ngược được (Add, Remove, Move, SetParams, Batch)
  EditHistory        ngăn xếp undo/redo, giới hạn theo bộ nhớ, gộp lệnh kéo
  ParamSchema        mô tả tham số từng ObjectType (khóa, kiểu, min/max, mặc định, trợ giúp)
  EditorQueries      tìm object tại điểm / trong khung, tìm object lỗi, nối trigger → group
  LevelPackage       đóng / mở gói zip (manifest.json, level.json, music.*, replay.json) trên Stream, kiểm tra giới hạn; không đụng đĩa, không đụng Unity
Game/Editor/                      (runtime, MonoBehaviour + uGUI)
  EditorController   vòng đời: mở level, chuyển Edit ↔ Playtest, autosave
  EditorInput        định tuyến chuột / phím / chạm, tách khỏi InputReader của lúc chơi
  EditorCamera       camera tự do (kéo, zoom, giới hạn)
  EditorCanvasView   vẽ lưới, lớp phủ, hitbox, bản mờ của cọ; dùng LevelView cho phần hiển thị thật
  EditorUI           thanh công cụ, palette, inspector, danh sách lỗi (dựng bằng UIFactory như GameUI)
  UserLevelStore     đọc/ghi/xóa/nhân bản level (kèm file nhạc), index, autosave
  LevelPackageIO     xuất/nhập zip: gọi LevelPackage, ghi/đọc file, xử lý trùng Id, báo lỗi
  UserMusicLoader    nạp file nhạc thành AudioClip (UnityWebRequestMultimedia), kiểm tra giải mã, cache, giải phóng khi rời level
  FilePicker         chọn / lưu file: hộp thoại hệ điều hành nếu có, nếu không thì trình duyệt file trong game
Editor/LevelEditorWindow.cs       (giữ, chỉ còn lớp mỏng gọi LevelEditModel)
```

Phụ thuộc theo hướng `Game → Core`, không ngược lại, đúng `TECH_PLAN` mục 2.1. `ParamSchema` thay cho `DefaultParams` và `ParamHelp` đang viết cứng trong `LevelEditorWindow`, và cũng là nguồn để dựng inspector có kiểu.

Quyết định: **giữ cửa sổ Unity Editor** như công cụ nâng cao cho người làm game (làm hàng loạt, level chính thức), nhưng cả hai dùng chung `LevelEditModel`. Không giữ hai bản logic.

### 5.3 Undo theo lệnh

Mỗi thao tác sinh một `EditCommand` có `Do` và `Undo`. Kéo hoặc vẽ liên tục gộp thành một `Batch`. Giới hạn: **200 lệnh hoặc 20 MB** [T], cái nào tới trước. Thay đổi metadata (tên, màu…) cũng là lệnh. Test: sau N thao tác ngẫu nhiên rồi undo hết thì `LevelSerializer.ToJson` giống hệt bản đầu.

### 5.4 Chế độ và chuyển trạng thái

```
        ┌──────────── Enter / nút Chơi thử ───────────┐
        ▼                                             │
   [Playtest] ── chết / Esc / thắng ──► [Edit] ◄── mở level
        │                                    ▲
        └── "Chơi như thường" (xác minh) ────┘
```

- Vào Playtest: lưu bản chụp `LevelData` (clone), gọi `GameApp.StartLevel` với dữ liệu trong bộ nhớ thay vì index trong catalog. Hiện `StartLevel(int index, bool practice, Replay autoplay)` chỉ nhận index, nên cần thêm một overload nhận `LevelData`. Cách chạy này tương đương `Playtest()` trong `LevelEditorWindow` (ghi file tạm rồi vào Play mode), nhưng không cần Play mode.
- Chết trong Playtest: hiện màn chết như bình thường, thêm nút **Về editor**. Không tự về editor để người chơi còn luyện.
- Về editor: giữ nguyên vị trí camera, vùng chọn, công cụ; đặt một **cờ** tại điểm chết gần nhất (hiện mờ) để người làm biết chỗ khó.
- "Test từ đây" bỏ qua trigger nằm trước điểm bắt đầu (đã đúng trong Core, theo IMPLEMENTATION 8.2).

---

## 6. Giao diện

### 6.1 Bố cục (màn ngang)

```
┌────────────────────────────────────────────────────────────────────┐
│ [←] Tên level *   [Undo][Redo]  [Đặt][Xóa][Chọn]  [Lưới][Hitbox]  [▶ Thử] [Lưu] │ thanh trên
├──────────┬─────────────────────────────────────────────┬───────────┤
│ Palette  │                                             │ Inspector │
│ (tab:    │            Canvas (camera tự do)            │ (object   │
│ Khối,    │                                             │ đang chọn │
│ Portal,  │                                             │ hoặc      │
│ Orb...)  │                                             │ Level)    │
├──────────┴─────────────────────────────────────────────┴───────────┤
│ x=123.5  y=4  · 842 object · snap 1 · zoom 20 block   · ⚠ 2 lỗi    │ thanh dưới
└────────────────────────────────────────────────────────────────────┘
```

- Mobile (màn dọc hoặc hẹp): palette và inspector thành ngăn kéo (drawer) đóng mở được, canvas chiếm toàn màn hình.
- Kích thước chạm tối thiểu **48 dp** [T]; tôn trọng vùng an toàn (`Screen.safeArea`).
- Dựng bằng `UIFactory` / uGUI như `GameUI` hiện tại, để thống nhất phong cách và không thêm phụ thuộc.
- Palette dùng cùng nhóm với `LevelEditorWindow.CreateGUI`: Khối và hazard, Portal form, Portal trạng thái, Tốc độ, Pad và orb, Khối đặc biệt, Trigger. Mỗi ô hiện sprite thật từ `ObjectVisuals`, không chỉ chữ.

### 6.2 Định tuyến input

Hiện `InputReader` gom Space, W, ↑, chuột trái và chạm thành **một** hành động nhảy, gán cạnh vào tick bằng `InputTimeline`. Trong editor:

1. `InputReader` bị **tắt** khi ở trạng thái Edit, bật khi vào Playtest. Không để click đặt block làm sinh ra lần nhảy trong mô phỏng ẩn.
2. `EditorInput` dùng `InputAction` riêng (Input System `1.20.0`), có phân biệt chuột trái / phải / giữa, cuộn, phím tắt, và chạm 1 hay 2 ngón.
3. Click có trúng UI hay không: dùng **raycast tại vị trí click**, không dùng `IsPointerOverGameObject()` trong callback (đã ghi trong ghi chú dự án, hàm đó đọc trạng thái UI của frame trước nên nuốt cú click đầu sau khi bấm nút UI).
4. Khi vào Playtest, bỏ qua sự kiện nhấn còn dính từ nút "Thử" để không nhảy ngay tick đầu (cùng nguyên tắc "bấm nút UI không tính là nhảy", IMPLEMENTATION 8.3).

### 6.3 Phản hồi cho người dùng

- Mọi thao tác lỗi đều có thông báo ngắn, nói rõ lý do và cách sửa (ví dụ "Trigger Move trỏ tới group 3 nhưng chưa có object nào thuộc group 3").
- Trạng thái lưu luôn thấy được: dấu `*` cạnh tên khi chưa lưu, biểu tượng "đang tự lưu".
- Thao tác phá hủy (xóa level, bỏ thay đổi) luôn hỏi lại. Xóa object thì không hỏi vì đã có Undo.

---

## 7. Chơi thử, xác minh và bộ giải

### 7.1 Xác minh bằng replay

Nguồn tin cậy duy nhất là chính người tạo thắng level **ở chế độ thường (không Practice)**. Khi đó:

1. Lấy chuỗi input của lượt thắng (là `Replay`, đã có sẵn do Core tất định).
2. Lưu cạnh level: `{guid}.replay.json` và băm nội dung level: SHA-256 của `LevelSerializer.ToJson` đã bỏ các trường không ảnh hưởng mô phỏng (`Name`, `Author`, `Song`, `SongOffset`, `Bpm`, thời gian tạo/sửa, vạch hướng dẫn nhịp, lớp chỉnh sửa, điểm xuất phát; tức mọi thứ chỉ phục vụ editor). Nhờ vậy đổi tên, đổi nhạc hay chỉnh nhịp không làm mất huy hiệu. `levelSha256` trong gói zip (9.2) dùng cùng cách băm này.
3. Khi nạp, nếu băm khớp thì chạy lại replay bằng Core (nhanh, không cần vẽ). Thắng thì hiện huy hiệu **Đã xác minh**. Khác băm (level đã sửa) thì bỏ huy hiệu cho tới khi thắng lại.

Replay chỉ tin được nếu Core tất định. Điều này đã có test ở 30, 60, 144 FPS. Cần thêm test: level người dùng ngẫu nhiên (sinh bằng code) + replay của bộ giải thì chạy lại ra đúng kết quả.

### 7.2 Bộ giải tự động

- Nút "Thử giải tự động" giữ ý nghĩa như trong editor hiện tại: chứng minh **có** đường thắng, không đo độ khó.
- Chạy chia lát: mỗi frame tối đa **4 ms** [T], tiến độ hiện thành thanh %, có nút **Hủy**. Cần thêm API chạy từng bước vào `LevelSolver` (hiện chỉ có `Solve(sim)` đồng bộ với `MaxNodes`). Nếu không thể chia lát sạch thì chạy trên luồng nền ở nền tảng hỗ trợ và tắt tính năng ở WebGL.
- Kết quả có ba trạng thái: **Có đường thắng**, **Không tìm thấy trong N nút** (không có nghĩa là bất khả thi, ghi rõ trên giao diện), **Bị hủy**.
- Bộ giải **không** thay thế xác minh bằng người tạo: có đường thắng không có nghĩa là người chơi làm được. Với level nhiều orb tùy chọn, bộ giải còn không ép được vài loại (đen, xanh dương, xanh lá, pad xanh dương, theo ghi chú dự án).

---

## 8. Giới hạn và an toàn dữ liệu

Level người dùng là dữ liệu **không tin cậy**, nhất là khi nhập file từ người khác.

| Giới hạn | Giá trị khởi điểm [T] | Lý do |
|---|---|---|
| Chiều dài level | 5.000 block (trần kỹ thuật `LevelData.MaxLength` = 20.000) | Bounds bộ nhớ và thời gian bake |
| Số object | 20.000 | `LevelView` dùng pool; level 4 (875 object) mới là mức lớn nhất đã đo, nên con số 20.000 cần đo lại trước khi chốt |
| Kích thước file | 5 MB | Chặn file khổng lồ trước khi parse |
| Độ sâu / độ dài chuỗi trong JSON | Theo giới hạn của `MiniJson` (cần thêm: độ sâu tối đa, độ dài chuỗi tối đa) | Chống file độc làm tràn stack hoặc bộ nhớ |
| Giá trị số | Từ chối `NaN`, `Infinity`; kẹp `x, y, scale, rot` vào khoảng hợp lệ | Số lạ làm hỏng SAT, lưới không gian, camera |
| Tên level, tác giả | 40 ký tự, bỏ ký tự điều khiển | Hiển thị và tên file |
| Số group, giá trị group | Group ID 1..9999 | Mảng theo group trong Core |
| Trigger | Tối đa 500; `Spawn` không được tạo vòng (A gọi B gọi A) | Chặn vòng lặp vô hạn trong mô phỏng. Cần kiểm tra Core hiện có xử lý chưa, nếu chưa thì validator phải chặn |
| Tên file | Chỉ GUID do game sinh, không lấy tên người dùng nhập | Chống path traversal khi nhập file |
| Nhạc `Song` | Hoặc là tên nằm trong danh sách nhạc đi kèm game, hoặc là giá trị cố định `user` (nhạc người chơi). Đường dẫn file nhạc luôn do game dựng từ GUID | Không để chuỗi người dùng đi vào đường dẫn hay `Resources.Load` |
| File nhạc | ≤ **20 MB**, ≤ **6 phút**, định dạng ogg / mp3 / wav [T] | PCM giải mã nằm trong RAM: 6 phút 44,1 kHz stereo 16-bit ≈ 63 MB. Đo trên máy yếu trước khi chốt |
| Nhận diện định dạng nhạc | Theo magic bytes (`OggS`, `RIFF…WAVE`, `ID3` / khung MPEG), bỏ qua đuôi file | Đuôi có thể giả. Phải giải mã thử thành công mới nhận |
| Gói zip: số entry | ≤ 8 | Gói hợp lệ chỉ có tối đa 4 file |
| Gói zip: tên entry | Chỉ nhận đúng whitelist `manifest.json`, `level.json`, `music.ogg\|mp3\|wav`, `replay.json`. Entry khác bỏ qua, không bao giờ ghi ra đĩa theo tên trong zip | Chặn zip-slip (`..\`, đường dẫn tuyệt đối) |
| Gói zip: kích thước giải nén | Mỗi entry không vượt trần của loại đó (json 5 MB, nhạc 20 MB), tổng ≤ 30 MB, **đếm byte thực khi đọc** chứ không tin `Length` ghi trong header | Chặn zip bomb |
| Gói zip: kích thước file zip | ≤ 25 MB | Chặn trước khi mở |

`LevelValidator` mở rộng thành hai mức: **Lỗi** (không cho lưu bản "đã sẵn sàng chơi", ví dụ thiếu `FinishLine`) và **Cảnh báo** (cho lưu, ví dụ object trùng vị trí). Lưu nháp luôn được phép.

---

## 9. Hệ quả cho phần còn lại của game

### 9.1 Menu

Thêm mục **Level của tôi** vào `ShowMenu`. Nút "Level Editor" hiện có đổi thành mở màn này. Màn chọn level hiện hiển thị level trong `LevelCatalog`, thêm tab **Của tôi** để chơi level đã tạo (có Practice như level thường).

### 9.2 Xuất / nhập level bằng file zip (F16)

#### Định dạng gói

Một file `.zip` chuẩn (người chơi mở được bằng trình giải nén thông thường), nén **deflate**, gồm:

| Entry | Bắt buộc | Nội dung |
|---|---|---|
| `manifest.json` | Có | `packageVersion` (=1), `levelFormatVersion`, `levelId` (GUID), `name`, `author`, `exportedUtc`, `levelSha256`, `music`: `null` hoặc `{ file, sha256, bytes, originalName, durationSec }`, `hasReplay` |
| `level.json` | Có | Đúng schema `LevelSerializer` (GDD 8.2), đã chuẩn hóa. `Song` = `user` nếu có nhạc người chơi |
| `music.ogg` / `music.mp3` / `music.wav` | Không | File nhạc gốc, **không mã hóa lại**. Đã có nén sẵn nên entry này lưu kiểu `Stored` thay vì deflate lần nữa |
| `replay.json` | Không | Replay thắng của người tạo, để máy nhận xác minh lại (7.1) |

Tên file zip gợi ý: `{tên level đã làm sạch}.zip`. Làm sạch: bỏ ký tự cấm của hệ điều hành, cắt 40 ký tự, nếu rỗng thì dùng `level`.

#### Xuất

1. Người chơi bấm **Xuất** (trong màn Level của tôi hoặc trong editor). Nếu level đang sửa dở, hỏi lưu trước.
2. Chạy `LevelValidator`. Có **Lỗi** thì cho phép xuất nhưng cảnh báo rõ ("level chưa chơi được, thiếu cột kết thúc"). Không chặn, vì người chơi có thể muốn gửi bản dở.
3. Hộp thoại xuất có:
   - Ô **Kèm nhạc** (chỉ hiện khi level có nhạc người chơi), mặc định bật.
   - Ô **Kèm replay xác minh** (chỉ hiện khi level đang ở trạng thái Đã xác minh), mặc định bật.
4. Chọn nơi lưu bằng `FilePicker` (mục 9.2.1). Ghi vào file `.tmp` rồi đổi tên, giống ghi level (5.1). Thất bại thì xóa `.tmp`, báo lý do.
5. Sau khi ghi xong, **đọc lại thử** gói vừa tạo bằng đúng `LevelPackage` mở gói (kiểm tra băm), rồi mới báo "Đã xuất". Không báo thành công khi chưa kiểm lại được.
6. Xuất không kèm nhạc: `manifest.music` vẫn ghi `originalName` và `sha256` để máy nhận biết level này cần nhạc nào. Khi nhập, hiện thông báo "Level này dùng nhạc `abc.ogg` nhưng gói không kèm", cho phép gắn nhạc sau bằng F17. Nếu có file trùng băm thì tự khớp.

#### Nhập

Luồng: chọn file → đọc vào `MemoryStream` có trần → xác nhận → lưu.

1. Chọn file `.zip` bằng `FilePicker`. Từ chối nếu quá 25 MB.
2. `LevelPackage` mở gói trên bộ nhớ và kiểm tra theo thứ tự:
   1. Là zip hợp lệ, số entry ≤ 8.
   2. Chỉ lấy entry có tên nằm trong whitelist (bảng mục 8). Entry khác bỏ qua và báo số lượng bị bỏ.
   3. Đọc từng entry có đếm byte thực; vượt trần thì dừng cả gói ("Gói vượt giới hạn kích thước").
   4. `manifest.json` và `level.json` đọc được; `levelFormatVersion` không lớn hơn bản game hiểu.
   5. `level.json` qua `LevelSerializer` và `LevelValidator`; các giới hạn mục 8 (số object, `NaN`, độ dài chuỗi).
   6. Nếu có nhạc: băm khớp `manifest.music.sha256`, nhận định dạng theo magic bytes, **giải mã thử** thành công, thời lượng ≤ 6 phút.
   7. Nếu có `replay.json`: chạy lại bằng Core ở nền. Thắng thì cấp huy hiệu Đã xác minh, không thì bỏ replay và không báo lỗi gói.
3. Mọi bước ở trên chạy **trước khi ghi bất cứ thứ gì** vào `UserLevels`. Lỗi ở đâu thì dừng ở đó, thư mục người dùng không đổi.
4. Hiện màn xem trước: tên, tác giả, số object, độ dài, có nhạc hay không, trạng thái xác minh, và các cảnh báo. Người chơi bấm **Nhập** hoặc **Hủy**.
5. Sinh **GUID mới** cho level nhập vào, đặt nhãn "Nhập từ ngoài". Giữ `levelId` gốc trong manifest để phát hiện trùng:
   - Đã có level cùng `levelId` và cùng `levelSha256`: báo "Level này đã có", không nhập lại.
   - Cùng `levelId` nhưng khác nội dung (bản sửa): hỏi **Thay thế** / **Giữ cả hai** (mặc định) / **Hủy**.
6. Ghi theo thứ tự: nhạc, level, replay, rồi cập nhật `index.json` cuối cùng. Ngắt giữa chừng thì lần mở sau dọn các file không có trong index.
7. Huy hiệu xác minh chỉ có khi bước 2.7 thắng trên máy này. Không tin cờ "đã xác minh" nằm trong gói.

#### 9.2.1 Chọn file

Unity không có hộp thoại chọn file có sẵn lúc chạy.

| Nền tảng | Cách làm |
|---|---|
| Windows / macOS / Linux | Hộp thoại gốc của hệ điều hành qua một plugin nhỏ (cần chọn, xem câu hỏi 7 mục 13) |
| Android / iOS (E8) | Hộp thoại hệ thống (Storage Access Framework / Document Picker) và share sheet khi xuất |
| Dự phòng cho mọi nền tảng | Trình duyệt file đơn giản trong game, chỉ duyệt trong `persistentDataPath/Imports` và `Exports`, kèm nút "Mở thư mục" |

Dự phòng này khiến tính năng dùng được mà không cần plugin: người chơi chép file `.zip` vào `Imports` rồi chọn trong game.

### 9.3 Nhạc người chơi (F17)

#### Nguồn nhạc

Trong bảng **Thông tin level** (F8), mục Nhạc có ba lựa chọn:

| Lựa chọn | `LevelData.Song` | Ghi chú |
|---|---|---|
| Nhạc tự sinh theo BPM | rỗng | Như hiện nay |
| Nhạc đi kèm game | tên trong danh sách `Resources/Music` | Như hiện nay |
| **Nhạc của tôi** | `user` | File nằm ở `{guid}.music.*` (5.1) |

`GameApp` thêm một nhánh khi chuẩn bị level: `Song == "user"` thì lấy `AudioClip` từ `UserMusicLoader`, ngược lại giữ `Resources.Load`. `PrepareMusic(bpm, name, clip, songOffset)` không đổi chữ ký.

#### Chèn nhạc

1. Bấm **Chọn nhạc…** → `FilePicker` (9.2.1) → chọn file ogg / mp3 / wav.
2. Kiểm tra theo bảng mục 8: kích thước, magic bytes, **giải mã thử**, thời lượng. Lỗi thì hiện lý do cụ thể ("Không giải mã được file này", "Dài quá 6 phút") và không đổi gì.
3. Chép nguyên file vào `{guid}.music.{đuôi}` (qua `.tmp`). Nếu level đã có nhạc cũ thì thay sau khi chép xong.
4. Đặt `Song = "user"`. Lưu `originalName` và băm trong siêu dữ liệu để xuất gói (9.2).
5. Thao tác này đi qua `EditHistory` như lệnh siêu dữ liệu, nên **Undo** gỡ nhạc vừa chèn. File nhạc cũ chỉ bị xóa khỏi đĩa khi lưu level (để Undo còn đường quay lại).

#### Chỉnh cho khớp nhịp

- **Nghe thử** ngay trong editor: phát / dừng / tua, có thanh âm lượng, tách khỏi mô phỏng.
- **Lệch nhạc** (`SongOffset`, giây): ô nhập số và nút ±0,01 s. Giá trị dương bỏ phần đầu bài, âm trì hoãn nhạc (đúng ngữ nghĩa trong `LevelData`).
- **BPM**: ô nhập số, và nút **Gõ nhịp** (người chơi bấm theo nhạc, lấy trung bình khoảng cách các lần bấm, bỏ giá trị lệch hẳn). BPM chỉ phục vụ vạch nhịp ở editor và nhạc tự sinh; nó không thay đổi mô phỏng.
- **Dạng sóng**: vẽ biên độ theo thời gian dọc theo trục x của canvas, cùng với vạch nhịp theo BPM và `SongOffset`, để đặt block đúng vào beat. Tính một lần khi nạp nhạc rồi cache dạng thu nhỏ (khoảng 1 mẫu / 10 ms), không tính mỗi frame. Mục "nên có", làm sau khi chèn và nghe thử chạy ổn.
- Đổi chiều dài level hoặc tốc độ làm tương quan giữa x và thời gian thay đổi; dạng sóng phải vẽ lại theo tốc độ tại từng đoạn (tốc độ đổi bằng portal).

#### Nạp lúc chơi

- `UserMusicLoader` dùng `UnityWebRequestMultimedia.GetAudioClip` với `file://` và `AudioType` suy ra từ magic bytes, **giải nén hết vào bộ nhớ** (không stream) để định thời chính xác theo `SongOffset` và tua được khi hồi checkpoint ở Practice.
- Nạp bất đồng bộ **trước khi** vào level (màn tải ngắn), không nạp giữa lúc chơi. Chưa nạp xong thì không vào được level.
- Giải phóng `AudioClip` khi thoát level hoặc editor (`Destroy`), chỉ giữ một clip tại một thời điểm.
- Không nạp được (file bị xóa, hỏng): level vẫn chơi được với nhạc tự sinh theo BPM, hiện thông báo một dòng, không chặn người chơi.
- Âm thanh bám theo đồng hồ vật lý như hiện nay, nên không đưa thêm phi tất định vào mô phỏng. Vì vậy **đổi nhạc không làm mất huy hiệu Đã xác minh**: băm xác minh chỉ tính các trường ảnh hưởng mô phỏng (trừ `Song`, `SongOffset`, `Bpm`, tên, tác giả).

#### Bản quyền

GDD mục 1 đã quy định không dùng nhạc của Geometry Dash. Với nhạc do người chơi chèn:

- Game **không** đi kèm, không tải và không lưu nhạc nào ngoài file người chơi tự chọn.
- Lần đầu chèn nhạc, hiện thông báo xác nhận một lần: *"Bạn chịu trách nhiệm về quyền sử dụng bản nhạc này."*
- Xuất kèm nhạc có dòng nhắc riêng (9.2). Mặc định vẫn bật vì người nhận cần nhạc mới chơi đúng như tác giả định.
- Game không có khả năng nhận diện bản quyền và không hứa là có. Ghi rõ điều này trong điều khoản và trong GDD.

### 9.4 Tiến độ và cài đặt

`GameSettings.ReportPercent` đang lưu % theo id level trong catalog. Với level người dùng, dùng GUID làm khóa. Đổi nội dung level (băm khác) thì xóa % cũ.

---

## 10. Test và nghiệm thu

### 10.1 Test tự động

| Tầng | Nội dung | Cách chạy |
|---|---|---|
| EditMode (dotnet) | `LevelEditModel`: đặt, xóa, snap, chọn, kéo, sao chép, dán, lật nhóm | `dotnet test Tools/CoreTests` |
| EditMode | Undo/Redo: chuỗi thao tác ngẫu nhiên rồi hoàn tác hết ra đúng bản đầu | cùng trên |
| EditMode | `ParamSchema` phủ mọi `ObjectType` có tham số; giá trị mặc định qua được validator | cùng trên |
| EditMode | Serializer: round-trip, version cũ, version mới bị từ chối, `NaN` bị từ chối, file quá lớn | cùng trên |
| EditMode | Replay xác minh: băm khớp thì pass, sửa 1 object thì mất xác minh; đổi tên / `Song` / `SongOffset` thì **không** mất | cùng trên |
| EditMode | `LevelPackage` round-trip: đóng gói rồi mở ra cho `level.json`, nhạc và replay giống hệt từng byte | cùng trên |
| EditMode | `LevelPackage` tấn công: entry tên `..\x`, `/abs`, tên trùng, 9 entry; zip bomb (header ghi nhỏ, nội dung thật lớn); `manifest` sai băm; `level.json` hỏng; nhạc có đuôi `.ogg` nhưng nội dung là exe; zip cụt. Mỗi ca phải bị từ chối với lỗi rõ ràng, không ném ngoại lệ ra ngoài và **không ghi gì lên đĩa** | cùng trên |
| EditMode | Nhận định dạng nhạc theo magic bytes cho ogg / wav / mp3 (có và không có thẻ ID3), file rỗng, file cắt ngang | cùng trên |
| EditMode | Gói không kèm nhạc: nhập vẫn được, `manifest.music` còn, báo thiếu nhạc; có file trùng băm thì tự khớp | cùng trên |
| EditMode | Nhập trùng `levelId`: cùng băm → "đã có"; khác băm → hỏi; Giữ cả hai sinh GUID khác nhau | cùng trên |
| PlayMode | Mở editor, đặt object bằng chuột ảo, lưu, thoát, mở lại, object còn đủ | `TestRunnerBridge.RunPlayMode` |
| PlayMode | Chơi thử rồi chết, quay lại editor đúng camera và vùng chọn | cùng trên |
| PlayMode | Click đặt block **không** sinh lần nhảy; vào Playtest thì click nhảy bình thường | cùng trên |
| PlayMode | Ngắt đột ngột lúc ghi file (mô phỏng): bản cũ vẫn đọc được | cùng trên |
| PlayMode | Chèn nhạc (sinh file wav/ogg nhỏ bằng code), vào level, `AudioClip` nạp được, `PrepareMusic` nhận `SongOffset`; xóa file nhạc thì level vẫn chơi được với nhạc tự sinh | cùng trên |
| PlayMode | Xuất zip rồi nhập lại vào thư mục trống: level, nhạc, huy hiệu xác minh còn nguyên; chơi bằng replay ra cùng kết quả | cùng trên |
| PlayMode | Vào / ra level có nhạc người chơi 20 lần liên tiếp: số `AudioClip` còn sống không tăng (không rò rỉ) | Profiler / `Resources.FindObjectsOfTypeAll` |
| PlayMode | `AllocationTests` với level người dùng 20.000 object: 0 B dưới marker `DashClone.*` trong lúc chơi | Profiler |

PlayMode phải chạy frame bằng `GameApp.AdvanceFrame(dt)` (Unity không tiến frame khi cửa sổ mất focus, xem ghi chú môi trường), không dùng thời gian thật.

### 10.2 Tiêu chí nghiệm thu

| # | Tiêu chí |
|---|---|
| A1 | Từ menu build (không Unity Editor), tạo level có block, spike, portal ship, orb, trigger Move, cột kết thúc; lưu; thoát game; mở lại thấy nguyên vẹn |
| A2 | Level vừa tạo chơi thắng ở chế độ thường thì có huy hiệu Đã xác minh; sửa một object thì huy hiệu mất |
| A3 | Kéo thả 1.000 object liên tục: editor ≥ 30 FPS trên máy mục tiêu [T]; Undo 200 lần không lỗi |
| A4 | Nạp file `.json` cố tình hỏng (thiếu ngoặc, số `1e999`, chuỗi 10 MB, group lặp vòng) thì game báo lỗi, không crash, không sửa file khác |
| A5 | Rút điện khi đang lưu: lần mở sau vẫn có bản trước hoặc bản autosave, không mất cả hai |
| A6 | Level cũ trong `Data/Levels` (1-4) mở được bằng "Sao chép để sửa" và `ToJson` ra kết quả tương đương byte-wise hoặc tương đương ngữ nghĩa |
| A7 | Không có byte cấp phát GC trong lúc chơi level người dùng lớn nhất cho phép, kể cả khi có nhạc người chơi |
| A8 | Chèn một file mp3 và một file ogg bất kỳ: nghe thử được, chỉnh `SongOffset` / BPM, chơi thấy nhạc chạy theo level; file giả (đổi đuôi) bị từ chối |
| A9 | Xuất level có nhạc ra `.zip`; mở zip bằng trình giải nén thường thấy đúng `manifest.json`, `level.json`, `music.*`; nhập vào bản cài khác (hoặc xóa level rồi nhập lại) được level giống hệt và nghe đúng nhạc |
| A10 | Nhập zip cố tình độc (zip-slip, zip bomb, nhạc giả, level hỏng) thì game báo lỗi, không crash, không có file nào xuất hiện ngoài thư mục `UserLevels`, thư mục người dùng không đổi |

---

## 11. Lộ trình

| Mốc | Nội dung | Phụ thuộc | Ước lượng thô [T] |
|---|---|---|---|
| **E0** ✔ | Chốt lỗi click-không-nhảy (chờ thử tay); `SongOffset` đã commit; cập nhật `IMPLEMENTATION.md` cho level 4 | — | nhỏ |
| **E1** ✔ | Tách `LevelEditModel`, `EditCommand`, `EditHistory`, `ParamSchema` vào Core; cửa sổ Unity Editor chuyển sang dùng chúng. Chưa có UI mới | E0 | vừa |
| **E2** ✔ | `UserLevelStore` + màn **Level của tôi** + `LevelData` thêm Id / Author / thời gian + đường nâng version | E1 | vừa |
| **E3** ✔ | `EditorController`, `EditorInput`, `EditorCamera`, `EditorCanvasView`: đặt, xóa, chọn, kéo, zoom bằng chuột + bàn phím | E1, E2 | lớn |
| **E4** ✔ | Palette, inspector có kiểu, group, lớp phủ, thông tin level; **Bảng Chỉnh (F19)**, lấy mẫu cọ / chọn cùng loại / chọn trái-phải / nhân đôi (F20), dán ánh xạ Group ID (F21), vị trí camera đã lưu + thanh trượt + zoom (F22), bảng phím + cài đặt (F26) | E3 | lớn |
| **E5** ✔ | Chơi thử (overload `StartLevel(LevelData)`), về editor, "Test từ đây", cờ điểm chết; **tùy chọn chơi thử + điểm xuất phát (F23)**, "Lưu và chơi" | E3 | vừa |
| **E6** ✔ | Xác minh bằng replay, giới hạn và validator hai mức, autosave, ghi file an toàn | E2, E5 | vừa |
| **E7** ✔ | Bộ giải chạy chia lát hoặc nền | E5 | vừa |
| **E8** ✔ | Cảm ứng (hai ngón, ngăn kéo), bố cục dọc, **công tắc Swipe (F27)**, nút nhích thay cho phím mũi tên | E4 | vừa |
| **E9** ✔ | Nhạc người chơi: `UserMusicLoader`, chèn / gỡ / nghe thử, kiểm tra magic bytes và giải mã, `Song = "user"` trong `GameApp`, `SongOffset` + BPM + Gõ nhịp; **phát nhạc theo camera + vạch hướng dẫn nhịp (F24)** | E2, E5 | vừa |
| **E10** ✔ | Xuất / nhập zip: `LevelPackage` (Core, test bằng dotnet), `LevelPackageIO`, `FilePicker` dự phòng trong game, màn xem trước khi nhập, xử lý trùng | E6, E9 | vừa |
| **E11** ✔ | Dạng sóng + vạch nhịp trên canvas; hộp thoại gốc của hệ điều hành cho `FilePicker`; template mở đầu (F18); lớp chỉnh sửa (F25) | E9, E10 | nhỏ–vừa |

Làm theo thứ tự trên; E1 và E2 không có UI nhưng mở khóa mọi thứ sau và test được hoàn toàn bằng `dotnet`.

---

## 12. Rủi ro

| Rủi ro | Mức | Giảm thiểu |
|---|---|---|
| Hai bản logic editor lệch nhau (cửa sổ Unity vs trong game) | Cao | E1: một model dùng chung, test chạy trên model |
| Input editor và input chơi đụng nhau (lỗi click đã gặp) | Cao | Bộ định tuyến tách riêng (6.2), test PlayMode cho cả hai chiều |
| Level lớn làm editor giật; `LevelView` pool phình giữa chừng (từng xảy ra, IMPLEMENTATION 8.4) | Trung bình | Cấp trước renderer cho cửa sổ đông nhất, đo ở 20.000 object trước khi chốt giới hạn |
| File độc từ người khác làm crash hoặc treo | Trung bình | Mục 8; thêm test fuzz nhỏ cho `MiniJson` và `LevelSerializer` |
| Undo chụp JSON toàn level chậm | Trung bình | Undo theo lệnh (5.3) |
| Bộ giải chạy lâu làm treo game | Trung bình | Chia lát, hủy được (7.2) |
| Người chơi tạo level bất khả thi rồi đăng | Thấp ở bản đầu (chưa có online) | Huy hiệu xác minh bằng replay; không có đường chia sẻ mà không kèm cảnh báo |
| Số [T] (giới hạn, thời gian autosave, kích thước chạm) chưa hợp lý | Thấp | Để trong một lớp cấu hình, chỉnh khi playtest |
| Mobile chưa có thiết bị để đo | Trung bình | E8 làm sau, không chặn E1–E7; ghi rõ như giới hạn hiện có của dự án |
| Gói zip độc từ người khác (zip-slip, zip bomb, nhạc giả) | Cao | Whitelist tên entry, không bao giờ dùng tên trong zip làm đường dẫn, đếm byte thực khi đọc, kiểm tra trước khi ghi (9.2); bộ test tấn công ở mục 10.1 |
| Giải mã nhạc ngốn RAM, có thể làm treo hoặc sập máy yếu | Trung bình | Trần 20 MB / 6 phút, nạp bất đồng bộ trước level, chỉ giữ một clip, đo trên máy yếu |
| Hỗ trợ mp3 khác nhau theo nền tảng của Unity (`UnityWebRequest`) | Trung bình | Kiểm giải mã thử ngay lúc chèn; mp3 không giải mã được thì báo rõ và gợi ý đổi sang ogg / wav. Cần thử trên từng nền tảng mục tiêu |
| `System.IO.Compression` trong Core: Core cấm tham chiếu Unity, nhưng cần xác nhận API zip có sẵn ở profile .NET của Unity 6 và trong `dotnet test` | Thấp | Kiểm tra ở E10 đầu tiên. Nếu không có, tách phần zip sang `Game` và giữ phần kiểm tra giới hạn, manifest trong Core |
| Không có hộp thoại chọn file sẵn trong Unity | Trung bình | Trình duyệt file dự phòng trong game (9.2.1), plugin hộp thoại gốc đưa vào sau (E11) |
| Bản quyền nhạc người chơi chèn vào và chia sẻ | Trung bình | Không đi kèm nhạc nào, xác nhận trách nhiệm, nhắc khi xuất, ghi rõ trong điều khoản (9.3). Đây là rủi ro pháp lý, không có biện pháp kỹ thuật thay thế |

---

## 13. Câu hỏi cần quyết định

1. **Có giữ cửa sổ Unity Editor song song không?** Đề xuất: giữ, dùng chung model (mục 5.2). Nếu muốn bỏ hẳn thì E1 gọn hơn nhưng mất công cụ làm level chính thức.
2. **Giới hạn kích thước level** (mục 8) tính theo block hay theo số object, hay cả hai? Đề xuất cả hai.
3. **Xác minh bắt buộc mới được xuất zip, hay chỉ là huy hiệu?** Đề xuất: không bắt buộc (người chơi có thể gửi bản dở cho bạn bè), gói chỉ ghi rõ có hay không có xác minh.
4. **Nền tảng đầu tiên**: PC rồi mobile (đề xuất), hay làm cảm ứng song song ngay từ E3? Làm song song làm E3 lớn hơn.
5. **Định dạng nhạc hỗ trợ**: đề xuất ogg, mp3, wav. Có cần bỏ mp3 để tránh khác biệt giữa các nền tảng (mục 12) không?
6. **Ghi chú đầu bài chưa nhận đủ**: câu yêu cầu kết thúc ở "lưu ý bật1" nên phần lưu ý bị cắt. Cần bổ sung vào đây (xem tin nhắn kèm).
7. **Hộp thoại chọn file trên PC** (9.2.1): dùng plugin hộp thoại gốc của hệ điều hành (thêm một phụ thuộc bên ngoài, cần bạn duyệt), hay chỉ làm trình duyệt file trong game ở bản đầu? Đề xuất: trình duyệt trong game trước (E10), plugin gốc sau (E11).
8. **Đuôi file gói**: dùng `.zip` thuần (người chơi mở được ngay bằng trình giải nén, theo yêu cầu), hay đặt đuôi riêng như `.dashlevel` (nội dung vẫn là zip, game nhận làm app mặc định trên mobile)? Đề xuất: `.zip` ở bản đầu.
9. **Điểm xuất phát (F23) lưu thế nào?** (a) thêm `ObjectType.StartPos` vào level, Core đọc khi bake; (b) khối `Editor` riêng trong JSON, chỉ editor dùng, bị loại khỏi hash. Đề xuất (b): không đụng simulation, replay cũ vẫn hợp lệ; chỉ chơi thử mới dùng. Level đăng thật luôn bắt đầu từ đầu.
10. **Vạch hướng dẫn nhịp (F24)** lưu trong `LevelData.Guidelines` (mảng thời gian, tối đa vài nghìn phần tử) hay chỉ tính ra từ BPM? Đề xuất: lưu mảng, loại khỏi hash, tính từ BPM khi người chơi chưa gõ.
11. **Lớp chỉnh sửa (F25)** có đáng làm ở bản đầu không? Level tối đa vài nghìn object thì lớp ít cần; đề xuất để sau E11, chỉ làm nếu người thử báo rối.
12. **Phím xung đột với GD** (14.8): giữ phím E3 hiện có (Q/E đổi cọ, R xoay, F/G lật), không đổi sang bố cục GD. Có đồng ý không, hay muốn thêm tùy chọn "bố cục phím kiểu GD"? Đề xuất: không làm tùy chọn ở bản đầu.

---

## 14. Đối chiếu với editor của Geometry Dash

Chỉ mượn **ý tưởng thao tác** (UX). Không dùng tên, hình, âm thanh hay dữ liệu của GD; theo GDD mục 1, game này có nhân vật, tên và asset riêng. Nguồn tham khảo là tài liệu hướng dẫn của cộng đồng, độ tin cậy trung bình (wiki Fandom trả về 402 nên không đọc được; một hướng dẫn trên Steam đã bị gỡ nên không dùng): [GD Creator School](https://gdcreatorschool.com), [DefKey: phím tắt GD](https://defkey.com), [Ludo.guide](https://ludo.guide). Cần đối chiếu lại với bản GD thật nếu muốn chép chi tiết con số.

### 14.1 Bảng đối chiếu

| Ý của GD | Quyết định | Ghi chú |
|---|---|---|
| Ba tab Build / Edit / Delete | **Đã có dạng khác** | Ta có công cụ Place / Erase / Select (E3), tương ứng 1:1. Giữ |
| Free Move, Snap | **Đã có** | Snap theo `EditorQueries.SnapSteps`, phím N đổi bước |
| Xoay 90° / 45° / tự do | **Mở rộng** | E3 mới xoay 90°. Thêm 45° và nhập góc ở Bảng Chỉnh (14.2) |
| Scale 0,25–4 | **Làm, có điều kiện** | `LevelObject.Scale` là một số float và validator đang cấm `Scale <= 0`. Chỉ cho object nào `ParamSchema` khai báo hỗ trợ scale; không có scale XY / Warp (xem 14.9) |
| Nhích bằng mũi tên với các bước 1/60, 1/15, 1/2, 1, 5 block | **Làm** | Bước của ta: 0,25 / 0,5 / 1 / 5 block (lưới của ta là 1 block, không cần 1/60). Thêm vào Bảng Chỉnh, rất cần cho cảm ứng |
| Copy, Paste, Copy+Paste | **Đã có + thêm Ctrl+D** | F20 |
| Paste State, Link Controls | **Bỏ** | Quá chuyên sâu, trigger của ta ít (7 loại) |
| Group ID, Regroup, Build Helper | **Làm một phần** | Ta đã có `GroupIds`. Thêm ánh xạ ID khi dán (F21, 14.3); bỏ Build Helper, Regroup |
| Editor Layers + khóa lớp | **Để sau** | F25, câu hỏi 11 |
| Select All Left / Right | **Làm** | F20 |
| Eyedropper (lấy mẫu) | **Làm** | F20, ít công, hữu ích |
| Swipe | **Làm cho cảm ứng** | F27, 14.7 |
| Playtest: Music, Ignore Damage, Show Clicks, Hide Path, No Grid/UI | **Làm** | F23, 14.4 |
| Start Pos + Auto-Pause | **Làm** | Câu hỏi 9. Chơi thử từ vị trí đặt; không thể xuất bản bằng điểm xuất phát tùy ý |
| Spawn Group | **Bỏ** | Không có trigger tương ứng |
| Vạch hướng dẫn nhịp (guidelines) bằng cách gõ theo nhạc | **Làm** | F24, 14.5. Ăn khớp với "Gõ nhịp" của E9 |
| Camera bookmark Ctrl+0–9 / Alt+0–9 | **Làm** | F22 |
| Thanh trượt trên cùng, nút zoom | **Làm** | F22, cần cho cảm ứng |
| Giới hạn undo 200, tăng được tới 1000 | **Tham khảo** | Của ta bị giới hạn bởi bộ nhớ; đặt trần cấu hình trong cài đặt (F26) |
| Menu tạm dừng: Save / Save and Play / Exit | **Làm** | E5: thêm "Lưu và chơi" |
| Bắt buộc qua màn mới được đăng | **Đã có dạng khác** | Ta dùng xác minh bằng replay (mục 7.1); câu hỏi 3 quyết định có bắt buộc không |
| Hàng nghìn trigger, màu, di chuyển, xoay, spawn... | **Ngoài phạm vi** | Mục 1.2 |

### 14.2 Bảng Chỉnh (F19)

Một bảng hiện khi có vùng chọn (ngăn kéo bên phải, hoặc dải dưới trên màn dọc):

- Nhích: `←↑↓→` theo bước đang chọn (0,25 / 0,5 / 1 / 5 block). Trên PC phím mũi tên đang dùng để pan camera (E3), nên khi có vùng chọn thì **Alt+mũi tên** = nhích, còn mũi tên thường vẫn pan.
- Xoay: ±90°, ±45°, nhập góc. Lật X / Y.
- Scale: chỉ hiện với object có hỗ trợ.
- Mọi thao tác là **một** `EditCommand` (nhóm lại), một lần Ctrl+Z hoàn tác cả cụm.
- Nhấn giữ nút nhích lặp lại, nhưng gộp cả chuỗi giữ thành một lệnh undo.

### 14.3 Dán có ánh xạ Group ID (F21)

Khi dán, mỗi `GroupId` xuất hiện trong clipboard được ánh xạ sang ID **trống nhỏ nhất** chưa dùng trong level; mọi trigger trong clipboard trỏ tới nhóm cũ sẽ trỏ sang nhóm mới tương ứng. Trigger trỏ tới nhóm **không** có trong clipboard giữ nguyên. Mục đích: copy một cụm cơ chế (trigger + vật thể bị điều khiển) mà không làm cụm cũ chạy theo. Test dotnet: dán hai lần, ID khác nhau; hash của level sau khi dán trùng với dựng tay.

### 14.4 Chơi thử và điểm xuất phát (F23)

- Tùy chọn trong menu chơi thử: **Phát nhạc**, **Bất tử** (không chết, và bản chơi này **không** được dùng để xác minh), **Hiện điểm bấm**, **Ẩn đường đi**, **Ẩn lưới / UI**.
- Điểm xuất phát đặt trong editor; chơi thử bắt đầu ở đó (kèm form, tốc độ, trọng lực hiện hành tại điểm ấy; cách tính chưa thiết kế, cần chạy mô phỏng nhanh từ đầu level tới điểm đó hoặc tính từ các portal/trigger đứng trước; chốt ở E5). Nếu chọn câu hỏi 9(b) thì lưu trong khối `Editor` riêng.
- Replay xác minh luôn bắt đầu từ đầu level; chơi thử từ điểm xuất phát hoặc bất tử không tạo huy hiệu xác minh.

### 14.5 Nhạc theo camera và vạch hướng dẫn (F24)

- Nút phát: nhạc chạy từ vị trí camera, camera cuộn theo đúng tốc độ level (`StartSpeed` và trigger tốc độ) để người làm đặt object khớp nhịp. Camera chạy thuần hiển thị, **không** gọi Core.
- Gõ nhịp: bấm phím / chạm theo nhạc, mỗi lần gõ ghi một thời điểm vào danh sách vạch. Vạch vẽ trên canvas, và có chế độ snap vào vạch.
- Vạch là dữ liệu editor: loại khỏi hash xác minh (danh sách loại trừ ở 7.1), không ảnh hưởng mô phỏng.

### 14.6 Lớp chỉnh sửa (F25, để sau)

Mỗi object có số lớp (0 là mặc định). Có thể ẩn hoặc khóa từng lớp; công cụ chọn và xóa bỏ qua lớp khóa. Chỉ là dữ liệu editor, loại khỏi hash. Làm khi người thử báo level rối.

### 14.7 Swipe cho cảm ứng (F27)

Trên màn cảm ứng một ngón vừa có thể kéo camera, vừa có thể vẽ. GD giải quyết bằng công tắc Swipe: bật thì kéo ngón là vẽ / chọn khung, tắt thì kéo là di chuyển camera; hai ngón luôn là pan + zoom. Ta làm vậy ở E8, đặt công tắc cạnh công cụ.

### 14.8 Phím tắt

| Phím | Chức năng | Ghi chú |
|---|---|---|
| Ctrl+Z / Ctrl+Y, Ctrl+Shift+Z | Undo / Redo | Đã có (E3) |
| Ctrl+C / X / V / A | Copy, cắt, dán, chọn hết | Đã có |
| Ctrl+S | Lưu | Đã có |
| R, F, G | Xoay 90°, lật X, lật Y | Đã có; **khác GD** (GD dùng Q/E để xoay) |
| Q / E hoặc `[` / `]` | Cọ trước / sau | Đã có; GD dùng Q/E để xoay nên **xung đột**, ta giữ nguyên (câu hỏi 12) |
| N | Đổi bước snap | Đã có |
| 1 / 2 / 3 | Place / Erase / Select | Đã có; GD dùng 1/2/3 cho Build/Edit/Delete nên tương thích |
| Home / End | Về đầu / cuối level | Đã có |
| Space + kéo, chuột giữa, cuộn | Pan, zoom | Đã có |
| **Ctrl+D** | Nhân đôi vùng chọn | Mới (F20) |
| **Alt+mũi tên** | Nhích vùng chọn | Mới (F19) |
| **I** | Lấy mẫu cọ từ object đang trỏ | Mới (F20) |
| **Ctrl+0–9 / Alt+0–9** | Lưu / gọi vị trí camera | Mới (F22); trên Windows Alt+số có thể bị hệ điều hành bắt, cần thử |
| **Enter** | Chơi thử | Mới (E5) |
| **Ctrl+Enter** | Phát nhạc theo camera | Mới (E9) |
| **F1** | Bảng phím | Mới (F26) |

### 14.9 Khác biệt cố ý so với GD

- Level của ta không có trigger màu, không có group tự do kiểu tạo cơ chế tùy ý; nên không chép Link Controls, Paste State, Build Helper.
- Scale chỉ là một số cho mọi trục (`LevelObject.Scale` hiện là float đơn). Scale XY / Warp cần đổi định dạng và bake, không làm ở bản đầu.
- Xác minh bằng replay có hash loại trừ trường editor, trong khi GD bắt buộc qua màn mới đăng; ta để câu hỏi 3 cho quyết định.
- Đơn vị lưới là 1 block; không có bước 1/60 block. Kích thước level giữ giới hạn mục 8.
- Phím tắt giữ theo E3 đã làm và đã có test; không đổi theo GD.
