# FDD: Danh mục object và mở rộng Level Editor (đối chiếu danh sách tham khảo GD)

**Trạng thái:** bản nháp thiết kế, chưa triển khai. Tiếp nối FDD_InGameLevelEditor (E0–E11 đã xong).
**Nguồn:** `GD_Editor_Reference.md` (danh sách tham khảo, tự nhận là gần đúng), code hiện tại của DashClone, GDD 5–8, bảng `GdObjectTable` (OpenGD, GD 2.1), kiểm tra web ngày 2026-10-29.
**Mục đích:** (1) kiểm duyệt danh sách tham khảo, (2) chốt thông số và cách hoạt động từng object, (3) đưa ra kế hoạch triển khai khớp kiến trúc hiện có.

Nhãn độ tin cậy: **[V]** đã kiểm chứng (code hiện tại hoặc nguồn ngoài), **[D]** quyết định thiết kế của DashClone, **[T]** tạm thời, cần đo hoặc đối chiếu khi triển khai.
Nhãn trạng thái: **Có** (đã làm), **Một phần**, **Chưa**.
Nhãn ưu tiên: **P0** nền tảng bắt buộc, **P1** nên có sớm, **P2** có thì tốt, **P3** để sau, **Bỏ** không làm.

Quy ước dự án: chỉ dùng GD làm ý tưởng UX và cơ chế. Không dùng tên riêng, đồ họa hay nhạc của GD. Tên hiển thị trong game là tên của DashClone (tiếng Việt).

---

## 1. Kiểm duyệt danh sách tham khảo

### 1.1 Lỗi sai hoặc lệch so với GD thật

| # | Mục trong danh sách | Vấn đề | Sửa lại | Độ tin cậy |
|---|---|---|---|---|
| A1 | 5. Orb: "Green Dash = dash, đảo gravity; Pink Dash = dash" | Bị đảo. Trong GD, **Dash orb xanh lá không đảo gravity**; **Dash orb hồng vừa dash vừa đảo gravity**. | Code DashClone đã đúng (`DashOrb(pink)`: hồng đảo gravity). Chỉ sửa tài liệu. | [V] code và nguồn ngoài: [GD Creator School](https://www.gdcreatorschool.com/docs/guides/gameplay-1/gameplay-objects/), [note.com](https://note.com/nekomou_hu/n/naa59ae570575?hl=en) |
| A2 | 12. "Số object và group tối đa tùy phiên bản" | Mơ hồ. Từ 2.2: **group tối đa 9999** (2.1 là 999), **giới hạn object đã bỏ**, color channel 1–999. | Dùng đúng số liệu. DashClone đã dùng `MaxGroupId = 9999`. | [V] [GD Wiki](https://geometrydash.wiki.gg/wiki/Update_2.2), [GD Creator School](https://www.gdcreatorschool.com/docs/guides/the-editor/using-ids/) |
| A3 | 10. "Color channel: có hơn 999 kênh" | Sai. Người dùng chỉ dùng được 1–999; trên 999 là các kênh đặc biệt (BG, Ground, Line, Middleground 1013/1014...). | Tách "kênh người dùng 1–999" và "kênh đặc biệt". | [V] nguồn trên; ID kênh đặc biệt khác ngoài 1013/1014 là [T] |
| A4 | 10. Z-layer "B4..B1, T1..T4" | Không đối xứng, có khả năng thiếu B5 hoặc thừa T4. Các nguồn tìm được không liệt kê tên layer. | DashClone đang dùng 7 layer `B4,B3,B2,B1,T1,T2,T3` (khớp GD 2.1). Giữ nguyên. Chỉ thêm layer khi đối chiếu được với editor thật. | [T] |
| A5 | 10. Danh sách cờ có "Don't Fade" hai lần ("Don't Fade, … Dont Fade") | Trùng lặp. | Danh sách cờ chuẩn: Don't Fade, Don't Enter, High Detail, No Glow, No Effects, No Touch, Hide, Extra Sticky, Scale Lock, Single Group, Group Parent. | [V] trùng lặp; tên cờ là [T] |
| A6 | 4.7 Teleport (portal) và 8.6 Teleport (trigger) | Là hai thứ khác nhau nhưng bị coi như một. Portal teleport là **cặp portal vào/ra**. Trigger Teleport là trigger riêng (2.2). | Tách: portal (đã có, ID 29/30) và trigger Teleport (Chưa, P3). | [V] portal; trigger là [T] |
| A7 | 8.1 "Hue, Gray Scale, Sepia, Invert Color, Color Shift" thuộc nhóm Màu | Khả năng cao thuộc nhóm **Shader** (2.2), không phải trigger màu. Hue/HSV trong màu là **thuộc tính** của kênh màu và Color trigger, không phải trigger riêng. | Chuyển sang nhóm Shader (Bỏ/P3). HSV là tham số của kênh màu. | [T] |
| A8 | 8.1 và 8.7 đều có "Edit Color" | Trùng lặp. | Giữ một mục. | [V] trùng lặp |
| A9 | 2.6 "Collision Block, Dynamic Block, Force Block, Hide/Invisible Block, Solid/Hazard toggle, Teleport Trigger Block" | Tên lẫn lộn. **Collision Block** có thật (khối có Block ID, dùng với Collision trigger). **Dynamic** là cờ của block, không phải loại object. **Hide** là cờ. "Solid/Hazard toggle" và "Teleport Trigger Block" không xác minh được. "Force Block" có thể có ở 2.2 nhưng chưa xác minh. | Chỉ giữ Collision Block (P2). Dynamic/Hide là cờ. Bỏ hai mục không xác minh. | Collision Block [V], còn lại [T] |
| A10 | 8.4 và 8.2 có "Camera ..." nhiều tên | Một số tên là gần đúng (Static Camera, Camera Offset, Camera Guide, Camera Edge, Camera Mode, Camera Rotate, Zoom). | Giữ làm tham chiếu, ưu tiên tập con trong §3.8. | [T] tên chính xác |
| A11 | 8.8 "Line Trigger, Object Trigger" | Không xác minh được là trigger riêng. Trong GD đây là **kênh màu** (Line, Object). | Xử lý như kênh màu đặc biệt. | [T] |

### 1.2 Thiếu trong danh sách tham khảo

| # | Thiếu | Ghi chú |
|---|---|---|
| M1 | Công cụ **Warp / Scale XY / Skew**, **Select Filter**, **Build Helper**, **Go to Group / Next Free**, **Layer lock** | Có ở GD 2.2. DashClone chọn không làm Warp, Scale XY, Build Helper (FDD 14.9). Select Filter, Next Free, Go to Group thuộc P1/P2 (§8). |
| M2 | Trigger **Gravity**, **Options**, **Reverse**, **Link Visible**, **Time Warp** có trong 8.x nhưng không có phần mô tả gameplay | Chỉ cần ở mức tham chiếu. |
| M3 | **Dash orb có hướng** (mũi tên) và chiều dash phụ thuộc xoay | DashClone: `DashAngle = -Rot·π/180`, góc cap ±70°. Cần ghi rõ ở §3.5. |
| M4 | **Portal Reverse** (đảo hướng chạy) | Không có trong danh sách; DashClone đã có (ID 36). |
| M5 | **Zone block D/J/S/H/F** | Của riêng DashClone, không tương ứng 1-1 với object GD. Giữ nguyên. |
| M6 | Orb và pad **dùng một lần / nhiều lần**, **đảo hướng** | Tham số `multi`, `reverse` của DashClone. Ghi ở §3.4–3.5. |

### 1.3 Mục có thật nhưng ngoài phạm vi DashClone

Shader trigger (Shockwave, Glitch, Chromatic, Pixelate...), Keyframe/Animate/Area trigger, hệ thống Item/Counter đầy đủ (Item Edit/Compare/Label, Persistent Item), Audio trigger (Song, SFX, Event, Time Control), Platformer mode, Particle tùy chỉnh, Text object, Custom object, Monsters/Icons/3D/Pixel theo chủ đề, Middleground. Bảng quyết định ở §13.

### 1.4 Phần đã đúng và khớp code

Ba tab Build/Edit/Delete; 8 form portal; Gravity Down/Up; Normal/Mini; Mirror; Dual; 5 mức tốc độ 0.5×–4×; orb Yellow/Pink/Red/Blue/Green/Black; pad Yellow/Pink/Red/Blue; Spider Orb/Spider Pad/Toggle Orb là object thật của 2.2. Nhóm cuối chưa có trong DashClone.

---

## 2. Trạng thái hiện tại của DashClone (cơ sở triển khai)

### 2.1 Bản đồ `ObjectType` (ID lưu trong file level, **không được đổi số**) [V]

| Dải | Nội dung | Còn trống |
|---|---|---|
| 1–7, 9 | Block, Slab, Spike, SpikeSmall, Saw, Slope, SlopeWide, FinishLine | 8 |
| 10–17 | Portal form (Cube…Swing) | |
| 20–30 | Gravity (thường/đảo/đổi), Size, Mirror, Dual, Teleport vào 29/ra 30 | 18–19 |
| 31–35 | Tốc độ 0.5×–4× | |
| 36 | Portal đảo hướng | 37–39 |
| 40–43 | Pad Pink, Yellow, Red, Blue | 44–49 |
| 50–57 | Orb Pink, Yellow, Red, Blue, Green, Black, DashGreen, DashPink | 58–59 |
| 60–64 | Zone D, J, S, H, F | 65–69 |
| 70–76 | Trigger Move, Toggle, Color, Alpha, Pulse, Spawn, Camera | 77–89 |
| 90–99 | Trang trí | ≥100 |
| 110–139 | Trang trí kiểu GD (đã dùng 110–132, 133–139 dự trữ) | |

Điểm mở rộng: thêm giá trị enum → khai báo trong `ObjectRegistry` (`CategoryOf`, `HitboxOf`, `IsPortal/IsPad/IsOrb/IsDecoration`) → đăng ký `IInteractable` → thêm `ParamSchema.For` → thêm vào `EditorPalette.Groups` và `DisplayName`.

**Hạn chế phải xử lý trước (P0):** mảng handler `new IInteractable[64 + 1]` trong `ObjectRegistry.BuildHandlers`. Mọi handler có ID > 64 sẽ không đăng ký được. Cần nới kích thước (đề xuất 256) hoặc dùng bảng tra theo dải. Các hàm `IsPad`, `IsOrb` dùng dải cứng (40–43, 50–57) cần nới thành 40–49 và 50–59 khi thêm Spider/Toggle.

### 2.2 Tham số chung và schema [V]

`ParamSchema` có `ParamKind {Float, Bool, Group, Color, Choice}`, `ParamDef (Key, Label, Kind, Default, Min, Max, Options, Required)`, `Validate`, `Parse/Format`, `SupportsScale`.

| Áp dụng | Tham số |
|---|---|
| Mọi object | `hidden` (bool), `opacity` (float) |
| Orb, Pad | `reverse` (bool); Orb thêm `multi` (bool) |
| Portal | `corridorBottom` (Dual); `freeMode` (bool, portal form 10–17 và Dual bật 27): Free Mode của GD 2.2, bỏ đáy/trần |
| Teleport vào | `dy` (float); nếu thiếu, `PairTeleports` tính từ cổng ra |
| Trang trí | `color`, `z` (B4…T3), `spin` |
| Trigger | xem §3.8 |

`LevelObject`: `Type, X, Y, Rot, FlipX, FlipY, Scale, GroupIds[], Layer, Params`. Scale trong editor 0.25–4; `LevelSerializer.MaxScale = 16`; `Scale ≤ 0` là lỗi validator; group ID hợp lệ 1–9999.

### 2.3 Hằng số vật lý liên quan (GD 2.2081) [V]

Tick 240 Hz. Tốc độ 8.372 / 10.386 / 12.914 / 15.6 / 19.2 block/s. `verticalTimeScale` 0.9. Người chơi 1 block, mini 0.5. Trần: ship 10, ball 8, ufo 10, wave 10, spider 9, swing 10. Dual: hành lang 9 / 10. Cube: jump 22.360064, gravity 114.98388, max fall 30, mini ×0.8.

**Đã biết còn lệch so với GD (không thuộc editor nhưng ảnh hưởng thiết kế hitbox) [T]:** inner hitbox 0.5 (GD 0.3), hitbox wave 0.4 (GD 0.333), tầm spider 27 px (chưa đổi). Ghi ở §12 như câu hỏi mở vì kéo theo bot Press Start (đang kẹt ở x≈226 trên nhánh `worktree-gd-import`, chưa merge).

---

## 3. Đặc tả từng nhóm object

Mỗi bảng ghi: object, trạng thái, hành vi chính xác, tham số. Giá trị lấy từ `Interactables.cs`, `PhysicsConfig.cs` và `GdObjectTable`; chỗ nào gọi "theo bảng trong code" là vì bảng theo form có nhiều ô, không chép lại ở đây để tránh lệch. Khi triển khai, dùng test dump (§9) để sinh bảng đầy đủ từ code.

### 3.1 Khối và địa hình

| Object | ID | Trạng thái | Hitbox (đơn vị block, trước scale/xoay) | Hành vi |
|---|---|---|---|---|
| Khối | 1 | Có [V] | 1×1 | Đặc. Đứng được trên mặt trên; chạm cạnh bên = chết (cube/robot...), chạm đáy tùy form |
| Tấm mỏng | 2 | Có [V] | 1×0.5, lệch y −0.25 | Đặc, nửa chiều cao |
| Dốc 1×1 | 6 | Có [V] | 1×1, mặt dốc 45° | Đi lên sang phải mặc định; lật bằng FlipX/FlipY/Rot |
| Dốc 2×1 | 7 | Có [V] | 2×1, ≈26.57° | Như trên (dốc thoải, khớp 22.5° gần đúng trong GD) |
| Cột kết thúc | 9 | Có [V] | 1×1000 | Chạm = thắng |
| Khối Outline / 3D / Pixel / theo chủ đề | — | Chưa, P2 | như Khối | Chỉ khác hình vẽ. **Không thêm ID.** Thêm tham số `skin` (Choice) cho Block/Slab/Slope/Spike, mặc định `solid` [D] |
| Ground, Ceiling | — | Có (do camera/level) [V] | — | Không phải object đặt được |

Quyết định [D]: biến thể khối khác nhau chỉ về hình thì dùng `skin`, không dùng ID mới, để file level nhỏ và ID không phình.

### 3.2 Hazard

| Object | ID | Trạng thái | Hitbox | Hành vi |
|---|---|---|---|---|
| Gai | 3 | Có [V] | `h.spikeWidth × h.spikeHeight`, đáy tại −0.5 | Chạm hitbox = chết |
| Gai nhỏ | 4 | Có [V] | `h.smallSpikeWidth × h.smallSpikeHeight` | Như trên |
| Cưa | 5 | Có [V] | Tròn, bán kính `0.5 × h.sawRadiusRatio`, scale được, có thể xoay hình | Chạm = chết |
| Hitbox riêng cho từng object | — | Có (importer) [V] | tham số `hbW, hbH, hbX, hbY, hbR` | Ghi đè hitbox; dùng cho object nhập từ file `.gmd` |
| Gai "ground", "thorn", gai chuỗi, quái vật | — | P2/Bỏ | | Biến thể hình: dùng `skin` + `hbW…`. Quái vật gây chết riêng theo loại: Bỏ |

Hitbox chuẩn theo GD nằm trong `GdObjectTable` (định dạng `id:type:h,w,x,y:rRadius:flag`, đơn vị px, 30 px = 1 block). Editor không hiển thị bảng này, chỉ importer dùng.

### 3.3 Portal

Cơ chế chung [V]: portal kích hoạt khi hitbox người chơi chạm `portalWidth × portalHeight`, một lần mỗi lần đi qua.

| Portal | ID | Trạng thái | Hành vi chính xác |
|---|---|---|---|
| Form: Cube, Ship, Ball, UFO, Wave, Robot, Spider, Swing | 10–17 | Có | Đổi form; `VelY × 0.5` khi đổi. `freeMode`: không dựng đáy/trần (camera theo người chơi); "Thử từ đây" sau portal Free Mode cũng không có biên |
| Gravity thường / đảo / đổi | 20–22 | Có | Đặt hoặc đảo gravity; kèm `VelY × 0.5` |
| Size Mini / Normal | 23, 24 | Có | Hệ số mini 0.5; mini nhân thêm 0.8 vào lực nhảy cube |
| Mirror bật/tắt | 25, 26 | Có | Chỉ đảo hướng hiển thị/camera, không đổi vật lý |
| Dual bật/tắt | 27, 28 | Có | Tách/gộp hai người chơi; `corridorBottom` đặt đáy hành lang (9/10). `freeMode` trên Dual bật = Free Fly Mode: hai icon vẫn đối xứng qua lưới nhưng không có đáy/trần; portal form trong dual cần `freeMode` riêng, nếu không biên sẽ dựng lại |
| Teleport vào / ra | 29, 30 | Có | Vào: `Y += dy`. `dy` lấy từ tham số hoặc `PairTeleports` tính từ cổng ra gần nhất. Cổng ra không có handler (category None) |
| Tốc độ 0.5×, 1×, 2×, 3×, 4× | 31–35 | Có | Đặt bậc tốc độ theo bảng §2.3 |
| Đảo hướng chạy | 36 | Có (riêng DashClone) | `Direction = −Direction`, vận tốc dọc giữ |
| Portal Gravity Up/Down riêng (GD có hai portal) | — | Đã gộp vào 20–22 | Không cần thêm |
| Trigger Teleport | — | Chưa, P3 | Xem §3.8 |

### 3.4 Pad

Công thức chung [V]: `VelY = 32 × (mini ? 0.8 : 1) × (ball/spider/swing ? 0.6 : 1) × hệ số loại`. Pad kích hoạt khi chạm, không cần bấm. Wave bỏ qua mọi pad trừ pad xanh dương. Tham số `reverse` đảo hướng hiệu lực theo gravity.

| Pad | ID | Trạng thái | Hệ số cơ bản | Ghi chú |
|---|---|---|---|---|
| Hồng | 40 | Có | 0.65 | Có hệ số riêng cho ship (0.35), ufo (0.4), ball (0.7); bảng đầy đủ trong `Interactables.cs` |
| Vàng | 41 | Có | 1.0 | |
| Đỏ | 42 | Có | 1.25 | Có hệ số riêng ship/ufo/mini; **không bị chặn trần tốc độ** |
| Xanh dương | 43 | Có | Đảo gravity rồi `−0.4` | Wave vẫn nhận |
| **Pad Spider** | 44 | **Chưa, P1** [T] | Dịch chuyển người chơi tới bề mặt đặc gần nhất theo hướng gravity ngược, rồi đảo gravity | Xem §3.4.1 |
| Pad Toggle | — | Chưa, không xác minh được | | Các nguồn tìm được chỉ nói **Toggle Orb**. Không thêm pad cho đến khi xác minh |

#### 3.4.1 Spider pad/orb (thiết kế, [T])

Hành vi theo mô tả GD 2.2: dịch chuyển tức thời tới nền/trần gần nhất rồi đảo gravity ([nguồn](https://geometrydash.wiki.gg/wiki/ORBIT) chỉ mô tả sơ). Với DashClone:
- Dùng lại thuật toán "spider" đã có của form Spider (tầm dò 27 px = 0.9 block, [T]) nhưng **tầm dò không giới hạn tới 9/10 block hành lang** [D]. Cần raycast dọc trong `GameSimulation` tới solid/slope gần nhất theo hướng ngược gravity. Nếu không có bề mặt: không làm gì và không tiêu thụ orb.
- Hướng mũi tên cố định, **không đổi theo gravity** (đúng mô tả GD).
- Orb dùng một lần trừ khi `multi`.
- Rủi ro: raycast trong sim phải xác định (deterministic) ở 240 Hz và rẻ; xem R3.

### 3.5 Orb

Công thức [V]: `VelY = yStart(speed) × (mini ? 0.8 : 1) × (ball/spider ? 0.7 : swing ? 0.6 : 1) × hệ số`. Orb cần bấm khi đang chạm (`RequiresPress`). Đơn dùng một lần mỗi lần đi qua trừ khi `multi = true`. `reverse` đảo hiệu lực.

| Orb | ID | Trạng thái | Hệ số cơ bản | Ghi chú |
|---|---|---|---|---|
| Hồng | 50 | Có | 0.72 | ship 0.37, ufo 0.42, ball 0.77 |
| Vàng | 51 | Có | 1.0 | robot 0.9 |
| Đỏ | 52 | Có | 1.38 | ship 1.0 (mini 1.4), ufo 1.02 (mini 1.36), ball/spider 1.34, robot 1.28; không bị chặn trần |
| Xanh dương | 53 | Có | Đảo gravity rồi `−0.4` | |
| Xanh lá | 54 | Có | Đảo gravity rồi `1.0` | ship 0.7 |
| Đen | 55 | Có | Vận tốc cố định −30 block/s | ufo 11.2/15, ship/wave/swing 14/15, spider 16.5/15; không bị chặn trần |
| Dash xanh lá | 56 | Có | Dash theo hướng mũi tên, **không đảo gravity** | Góc cap ±70° (`DashAngle = −Rot·π/180`); `DashVelY = sin(góc) × 2 × tốc độ ngang / 0.9` |
| Dash hồng | 57 | Có | Như trên, **đảo gravity** | Khớp GD (§1.1 A1) |
| **Orb Spider** | 58 | **Chưa, P1** [T] | Như Pad Spider (§3.4.1) | |
| **Orb Toggle** | 59 | **Chưa, P1** [T] | Khi bấm: kích hoạt group đích như trigger Toggle hoặc Spawn | Tham số: `target` (Group, bắt buộc), `mode` (Choice: `toggle`/`spawn`), `on` (bool, dùng với mode=toggle), `multi`. Là object `Script`, không đổi trạng thái người chơi |

Wave chỉ nhận orb xanh dương và xanh lá, với `VelY = 0` [V].

### 3.6 Khối đặc biệt (Zone, riêng DashClone) [V]

Ẩn khi chơi, hiện mờ trong editor. D: an toàn cho wave; J: tắt nhảy tự động; S: dừng dash; H: an toàn khi chạm đáy cho cube/robot/spider; F: đảo gravity khi chạm đáy. "Force block" ghi [V] trong GDD nhưng **chưa cài** (xem Q4). Không có tương ứng 1-1 trong GD, không cần đối chiếu.

### 3.7 Vật thu thập (Chưa)

| Object | ID đề xuất | Ưu tiên | Hành vi [D] |
|---|---|---|---|
| Xu bí mật | 100 | P2 | Hitbox tròn bán kính 0.5. Chạm = nhặt, hiện đã nhặt. Trạng thái nhặt là một phần `PlayerState` snapshot (hoàn tác khi chết). Chỉ ghi nhận khi thắng |
| Xu người dùng | 101 | P2 | Như trên, hiển thị khác; tối đa 3 mỗi level (validator) |
| Collision Block | 102 | P2 | Khối vô hình có `blockId` (Group), không gây chết, không đặc; chỉ báo va chạm cho Trigger Collision (208). Hitbox 1×1 |
| Chìa khóa, Pickup item | — | P3/Bỏ | Cần hệ thống item/counter; để sau |

### 3.8 Trigger

Cơ chế hiện có [V]: kích hoạt khi **icon chính đi qua x của trigger** (nằm ngoài sim vật lý, theo vị trí x); ẩn khi chơi; có `TargetGroup`; `SpawnOnly` đánh dấu trigger chỉ chạy khi bị Spawn gọi. Giới hạn hàng đợi Move/Spawn/Alpha đã bỏ (commit `ea5b3c5`).

#### Đã có (7)

| Trigger | ID | Tham số hiện tại |
|---|---|---|
| Move | 70 | `target` (Group), `dx`, `dy`, `duration`, `easing` (`linear`/`inOut`) |
| Toggle | 71 | `target`, `on` |
| Color | 72 | `channel` (`bg`/`ground`), `color`, `duration` |
| Alpha | 73 | `target`, `opacity`, `duration` |
| Pulse | 74 | `channel`, `color`, `fadeIn`, `hold`, `fadeOut` |
| Spawn | 75 | `target`, `delay` |
| Camera | 76 | `zoom`, `offsetY`, `duration` |

#### Đề xuất mở rộng

Dải ID mới cho trigger: **200–249** (200–209 dùng ngay, 210–249 để dành; 77–89 giữ trống cho mở rộng nhanh các trigger cùng họ). Cập nhật `CategoryOf` để coi dải này là `Script`.

| Trigger | ID | Ưu tiên | Tham số (kiểu, miền, mặc định) | Hành vi |
|---|---|---|---|---|
| Stop | 200 | P1 | `target` (Group, bắt buộc) | Dừng mọi tween Move/Alpha/Rotate/Scale đang chạy trên group; giữ vị trí hiện tại |
| Rotate | 201 | P1 | `target`, `degrees` (−36000..36000, 90), `duration` (0..60, 1), `easing`, `center` (Group, 0 = tự xoay quanh tâm), `lockRot` (bool) | Xoay group quanh tâm; hitbox xoay theo (xem R1) |
| Scale | 202 | P2 | `target`, `factor` (0.1..10, 1), `duration`, `easing`, `center` | Scale group quanh tâm; clamp `LevelSerializer.MaxScale = 16` (xem R1) |
| Follow | 203 | P2 | `target`, `follow` (Group), `xMod`, `yMod`, `duration` | Group đích theo di chuyển của group `follow` |
| Touch | 204 | P1 | `target`, `mode` (`toggle`/`spawn`), `holdMode` (bool), `dualMode`, `on` | Kích hoạt khi người chơi **bấm** (hoặc chạm) trong khi trigger nằm trong khoảng nhìn; dùng cho tương tác bấm |
| Count | 205 | P2 | `item` (1..9999), `target`, `count` (int, 1), `activate` (bool), `spawn` (bool) | So sánh bộ đếm item; cần hệ thống item tối thiểu (Q3) |
| On Death | 206 | P2 | `target`, `on` | Chạy khi người chơi chết (dùng cho hiệu ứng practice) |
| Random | 207 | P2 | `chance` (0..100, 50), `target1`, `target2` | Chọn ngẫu nhiên có seed cố định theo attempt để giữ xác định |
| Collision | 208 | P2 | `blockA`, `blockB` (Group), `target`, `onExit` | Cần Collision Block (ID 102) |
| Shake | 209 | P2 | `strength` (0..50, 1), `interval`, `duration` | Rung camera, không ảnh hưởng vật lý |
| Camera tĩnh/offset | — | P2 | gộp vào Camera 76 bằng tham số bổ sung | Tránh ID mới |
| Gravity, Reverse, Teleport (trigger) | — | P3 | | Có portal tương ứng; chỉ làm nếu cần điều khiển từ xa |
| Gradient, BG/Ground trigger, Line, Object | — | P3 | | Cần hệ kênh màu đầy đủ (E14) |

Mở rộng tham số cho trigger hiện có:
- **Easing (P1):** từ `linear`/`inOut` thêm `easeIn`, `easeOut`, và tham số `rate` (0.1..20, mặc định 2). GD có 19 kiểu easing; chỉ thêm elastic/bounce/exponential/sine ở P2 [D].
- **Color/Pulse (P1):** `channel` hiện là Choice `bg|ground`; chuyển thành **số 1..999 hoặc tên đặc biệt**. Giữ giá trị chuỗi cũ để không phá level đã lưu (xem R4).

### 3.9 Trang trí [V]

IDs 90–99: ô vuông, khối, tròn, vòng, tam giác, dốc, đốm sáng, mũi tên, bánh răng, thanh mảnh. Chỉ là hình, không va chạm, không ảnh hưởng sim. Tham số: `color`, `z` (`B4`…`T3`, mặc định `B1`), `spin`. Không làm: Icon, Particle, Text, Custom object, Monster (§13).

---

## 4. Thuộc tính object

| Thuộc tính GD | Trạng thái | Quyết định |
|---|---|---|
| Z-layer | Có (chỉ trang trí) | Giữ 7 layer. Chưa mở rộng cho khối/hazard (P3) |
| Z-order trong layer | Chưa | P3 |
| Editor layer L1, L2... | Có | Giữ |
| Group ID | Có (1..9999, nhiều ID/object) | Giữ |
| Parent group | Chưa | P3, chỉ khi làm Follow/Rotate |
| Color channel | Một phần (bg/ground cho trigger; `color` cho trang trí) | P1 (E14) |
| Item/Collision/Control ID | Chưa | P2 cùng Count/Collision |
| `hidden` | Có | Giữ |
| `opacity` | Có | Giữ |
| No Touch | Chưa | **P1**, tham số `noTouch` (bool): object không va chạm nhưng vẫn vẽ [D] |
| Don't Fade, Don't Enter, No Glow, No Effects | Chưa | P3, chỉ ảnh hưởng hiển thị; cần hệ enter-effect trước |
| High Detail | Chưa | Bỏ (không có chế độ giảm chi tiết) |
| Scale Lock, Single Group, Extra Sticky | Chưa | Bỏ (là cờ editor/vật lý đặc thù) |
| HSV theo object | Chưa | P3 |
| Teleport (cờ), Ground | Chưa | Bỏ |

Không làm Scale X/Y riêng, Warp, Link Controls, Paste State, Build Helper (FDD 14.9).

---

## 5. Cài đặt level

| Mục | Trạng thái | Ghi chú |
|---|---|---|
| Start settings (form, kích thước, tốc độ, gravity, mirror, dual) | Có một phần: `EditorMeta.StartPos` | Kiểm tra StartPos có đủ trường dual/mirror khi triển khai (Q5) |
| Level length | Có (`MaxLength` 20000) | Mâu thuẫn FDD (5000) → Q1 |
| Nền/ground/line color | Có một phần | Mở rộng cùng kênh màu (E14) |
| Music offset, bài nhạc người dùng | Có (MusicTools, user music) | |
| Guideline | Có (≤ 5000) | |
| Bookmark | Có | |
| Dual startpos, Platformer, Platformer startpos | Chưa / Bỏ | Platformer: ngoài phạm vi |

---

## 6. Giới hạn

| Giới hạn | GD 2.2 | DashClone hiện tại [V] | Đề xuất |
|---|---|---|---|
| Group ID | 9999 | 9999 | Giữ |
| Color channel người dùng | 999 | — | 999 |
| Object / level | Không giới hạn | FDD: 20000; validator mặc định `int.MaxValue` | Editor áp 20000, validator cấu hình qua `Limits.MaxObjects` |
| Trigger / level | — | FDD: 500; mặc định `int.MaxValue` | Áp 500, nhưng xem R2 vì trigger Move/Spawn không còn bị giới hạn hàng đợi |
| Chiều dài | — | `MaxLength` 20000; FDD 5000 | Q1 |
| Kích thước file | — | FDD 5 MB | Giữ |
| Scale | — | Editor 0.25–4; serializer tối đa 16 | Giữ |
| Xu | 3/level | — | 3 |

---

## 7. Thay đổi kiến trúc

### 7.1 Core
1. **`ObjectType`**: thêm 44, 58, 59, 100–102, 200–209. Chỉ thêm, không đổi số cũ.
2. **`ObjectRegistry`**: nới mảng handler (≥ 256) hoặc đổi sang tra theo dải; nới `IsPad` (40–49), `IsOrb` (50–59), thêm `IsScriptTrigger` (70–76 và 200–249); `HitboxOf` cho object mới; `CategoryOf` cho xu và collision block.
3. **`Interactables.cs`**: `SpiderPad`, `SpiderOrb`, `ToggleOrb` theo giao diện `IInteractable { RequiresPress; EventType; Activate(sim, player, ref p, in obj) }`. `SimEventType` thêm sự kiện tương ứng nếu cần phát hiệu ứng.
4. **`ParamSchema`**: thêm `ParamKind.Int` (hoặc Float có bước 1) cho `count`, `item`; thêm Choice `skin`, `mode`; mở rộng `easing` và thêm `rate`; thêm `noTouch`. Giữ nguyên key cũ.
5. **`LevelBaker` / `BakedObject`**: thêm `NoTouch` (bỏ khỏi phát hiện va chạm nhưng giữ chỉ số nguồn cho view), `Skin` (chỉ view). Trigger mới đi qua `Script` giống Move (có `TargetGroup`, `SpawnOnly`).
6. **`LevelValidator`**: thêm kiểm tra: Toggle Orb thiếu `target`; Count thiếu `item`; số xu > 3; `degrees`/`factor` ngoài miền; trigger tham chiếu group không có object nào (cảnh báo, không phải lỗi, giống Move hiện có).
7. **`LevelSerializer`**: xác nhận ID kiểu `int` (không phải `byte`) để lưu ID ≥ 100. Nếu không, đổi định dạng có số phiên bản (Q2).
8. **`EditorPalette`**: nhóm mới "Vật thu thập"; thêm Spider/Toggle vào "Pad và orb"; trigger mới vào nhóm Trigger (cân nhắc tách "Trigger logic" và "Trigger chuyển động"); thêm `DisplayName` (VD: "Pad nhện", "Orb nhện", "Orb kích hoạt").

### 7.2 Game
- `ObjectVisuals`: hình cho Spider/Toggle orb, xu, collision block (chỉ hiện trong editor).
- `TriggerEffects`: Stop, Rotate, Scale, Shake, Follow.
- `EditorInspector`: tự dựng từ `ParamSchema`, nên tham số mới hiện không cần code thêm, trừ kiểu `Int` mới.
- `PlaytestTrace`: ghi thêm sự kiện nhặt xu và kích hoạt trigger mới để hiển thị đường chạy.

### 7.3 Dữ liệu
Level cũ phải tiếp tục tải được: không đổi tên key tham số, không đổi nghĩa ID. `channel` chấp nhận cả `"bg"`/`"ground"` lẫn số (`"1"`…`"999"`).

---

## 8. UI editor

| Việc | Ưu tiên | Ghi chú |
|---|---|---|
| Palette: nhóm mới, tìm kiếm F3 theo tên mới | P0 | `Search` đã khớp tên hiển thị, tên kỹ thuật và tên nhóm |
| Inspector: ô `skin`, `noTouch`, `mode` | P0 | Tự sinh từ schema |
| Select Filter (lọc chọn theo loại/layer/group) | P1 | Giảm thao tác khi level lớn |
| Go to Group / Next Free Group | P1 | Tìm group chưa dùng 1..9999 |
| Hiển thị đường nối trigger → group đích | P2 | Giúp debug trigger logic |
| Layer lock | P3 | |

Phím tắt: giữ nguyên bộ phím E3 (R/F/G, Q/E, N, 1/2/3...). Không thêm phím mới trùng.

---

## 9. Kiểm thử (dotnet, Core)

1. **Hằng số:** test dump bảng hệ số pad/orb theo form và so với giá trị trong §3.4–3.5; đổi giá trị phải sửa test.
2. **Interactable:** mỗi handler mới một test: Spider pad dịch chuyển tới bề mặt gần nhất và đảo gravity; không có bề mặt thì không đổi trạng thái; Toggle Orb gọi đúng group; `multi` và `reverse`.
3. **Determinism:** chạy cùng level hai lần với cùng input, so snapshot `PlayerState` từng tick (240 Hz), có Random trigger.
4. **Tương thích ngược:** nạp các level mẫu hiện có, kết quả bake giống nhau trước/sau khi nới `ObjectRegistry`.
5. **Validator:** từng luật mới ở §7.1.6.
6. **Serializer:** vòng đi-về với ID ≥ 100 và tham số mới; level cũ với `channel = "bg"`.
7. **Handler array:** test không còn `HandlerOf` trả null cho object có `IInteractable` khai báo.

---

## 10. Lộ trình (tiếp E11)

| Mốc | Nội dung | Ưu tiên | Phụ thuộc |
|---|---|---|---|
| E12 | Nền tảng: nới `ObjectRegistry`, kiểm tra serializer, `ParamKind.Int`, `skin`, `noTouch`, mở rộng easing, test tương thích ngược | P0 | |
| E13 | Spider pad/orb, Toggle orb, palette, hình, test | P1 | E12, raycast bề mặt trong sim |
| E14 | Kênh màu 1..999 + kênh đặc biệt, Color/Pulse theo kênh, `color` cho khối | P1 | E12 |
| E15 | Trigger logic: Stop, Touch, Collision Block + Collision, xu | P1/P2 | E12 |
| E16 | Trigger chuyển động: Rotate, Scale, Follow, Shake | P1/P2 | R1 |
| E17 | UX: Select Filter, Go to/Next Free Group, đường nối trigger | P1/P2 | Đã làm (Core có test; Game chưa qua Unity) |
| E18 | Count/Item, On Death, Random | P2 | Đã làm (Core có test; Game/Editor chưa qua Unity) |
| E19 | Đồng bộ trigger GD: touch-activated, Camera Offset/Static/Follow, Pulse group + kênh P1/P2/3DL/Lbg, Move khóa người chơi, End/Hide/Trail/Reverse/Teleport | P1 | Đã làm (Core có test; Game chưa qua Unity) |

---

## 11. Rủi ro

| # | Rủi ro | Giảm thiểu |
|---|---|---|
| R1 | Rotate/Scale đổi hitbox lúc chạy, làm hỏng giả định hitbox tĩnh của baker và culling (commit `60d96bb`) | Bước đầu chỉ hỗ trợ xoay quanh tâm với hitbox hộp xoay (OBB); chưa cho Scale đổi hitbox, chỉ hình |
| R2 | Bỏ giới hạn hàng đợi trigger nhưng thêm giới hạn 500 ở validator → mâu thuẫn | Quyết ở Q1; ghi trong validator thay vì runtime |
| R3 | Raycast bề mặt cho Spider orb tốn chi phí ở 20k object | Dùng cùng lưới không gian (cell) của sim; chỉ truy vấn khi kích hoạt |
| R4 | `channel` đổi từ Choice sang số có thể làm level cũ hỏng | Chấp nhận cả hai dạng; test §9.6 |
| R5 | ID ≥ 100 và dải 200–249 có thể không vừa kiểu lưu hiện tại | Q2 |
| R6 | Mô tả hành vi Spider/Toggle/Collision lấy từ nguồn mô tả sơ, thiếu số liệu | Đánh dấu [T]; đo bằng editor thật trước khi chốt |
| R7 | Mục danh sách tham khảo không xác minh được (A7, A9, A11) có thể gây thêm object thừa | Không làm cho tới khi xác minh |

---

## 12. Câu hỏi mở

- **Q1.** Giới hạn chiều dài: `LevelData.MaxLength = 20000` hay FDD ghi 5000? Giới hạn 500 trigger còn hợp lý khi hàng đợi đã bỏ?
- **Q2.** `LevelSerializer` lưu ID bằng kiểu nào? Có cần phiên bản định dạng mới khi dùng ID ≥ 100?
- **Q3.** ~~Có làm hệ thống Item/Counter tối thiểu (Count, Pickup) hay để sau?~~ **Đã chốt ở E18:** làm bản tối thiểu, bộ đếm suy ra từ trạng thái nhặt của `ItemPickup`, không thêm trạng thái snapshot.
- **Q4.** Force block ghi [V] trong GDD nhưng chưa cài: cài hay bỏ khỏi GDD?
- **Q5.** `EditorMeta.StartPos` hiện lưu những trường nào (form, size, speed, gravity, mirror, dual)?
- **Q6.** Chỉnh hitbox lệch (inner 0.5→0.3, wave 0.4→0.333, spider 27 px) làm trước hay sau khi merge `worktree-gd-import`? Việc này ảnh hưởng bot Press Start (717/2702).
- **Q7.** Mở rộng Z-layer cho khối/hazard (P3) có cần không?
- **Q8.** ~~Spider orb: tầm dò tối đa bao nhiêu block?~~ **Đã chốt ở E13:** `padOrb.spiderRange = 20` block [T], chỉnh được trong `PhysicsConfig`.

### Ghi chú triển khai E13

- ID mới (chỉ thêm, không đổi số cũ): `PadSpider = 44`, `OrbSpider = 58`, `OrbToggle = 59`. Cả ba thuộc nhóm Trigger theo `ObjectRegistry.CategoryOf` (không phải Script trigger).
- `IConditionalInteractable.CanActivate` cho handler biết có kích hoạt được không **trước** khi đánh dấu đã dùng. Spider pad/orb không tìm thấy mặt bám trong tầm thì không bị tiêu thụ và không nuốt cú bấm của form (`TouchingUsableOrb` bỏ qua orb đó).
- Dò mặt bám: `GameSimulation.FindSpiderSurface`, chỉ xét block đặc (bỏ qua slope), dùng bộ đệm truy vấn riêng `_query3`. Form Spider vẫn dùng chung `TrySpiderTeleport` với tầm `spider.ceiling + 1` và hành vi cũ.
- Wave bỏ qua Spider pad/orb. Tham số `reverse` đảo hướng chạy sau khi dịch chuyển.
- Toggle orb: tham số `target`, `mode` (`toggle` | `spawn`), `on`, `delay` (mode spawn, giây), cùng `multi`/`reverse`. Mode toggle gọi `SetGroupVisible`; mode spawn gọi `QueueSpawn` (dùng chung với trigger Toggle/Spawn). Validator cảnh báo khi thiếu group đích hoặc group rỗng (`EditorQueries.TargetsGroup`).
- Nhập GD: `3004 → OrbSpider`, `3005 → PadSpider`. `1594` (orb Toggle của GD) vẫn nằm trong danh sách chưa nhập vì tham số GD khác mô hình group của DashClone.
- Test: `Assets/Tests/EditMode/SpiderOrbTests.cs` và `Spider_Pad_And_Orb_Map_To_Types` trong `GdImporterTests`.

### Ghi chú triển khai E14

- Kênh: người dùng 1..999; đặc biệt `bg = 1000`, `ground = 1001`, `line = 1002`, `object = 1004` (`ColorChannel`). Tham số `channel` nhận số, chuỗi số, hoặc tên đặc biệt; level cũ dùng `"bg"`/`"ground"` vẫn đọc như cũ (R4 đã giải quyết, có test).
- Core có `Rgb` (không dùng `UnityEngine.Color`) và `ColorChannelState`: mỗi kênh một slot gồm tween (Color trigger) và nhịp sáng (Pulse trigger), độc lập nhau. Nền và sàn chỉ là hai kênh đặc biệt. Kênh không có trong level thì `Apply`/`Pulse` không làm gì.
- Màu gốc của kênh lưu ở `LevelData.ChannelColors` (khối `"channels"` trong JSON, chỉ ghi khi có mục; trắng = mặc định thì bỏ mục). Bg/Ground vẫn dùng `BackgroundColor`/`GroundColor` qua `BaseColorOf`/`SetBaseColor`. Sửa trong bảng thông tin level của editor (dòng "Kênh màu").
- **Lệch so với bản FDD gốc:** khối nhận tham số tùy chọn **`channel`** (không phải `color`) để khỏi trùng khóa `color` dạng hex của trang trí và trigger. `channel` của trang trí ghi đè `color` hex. `ParamSchema.SupportsChannel` = khối có skin, Saw và trang trí. Trigger Color/Pulse giữ `channel` bắt buộc, mặc định `"bg"`, nên chuỗi mặc định không đổi.
- Chưa làm: kênh `line` chưa có chỗ vẽ (vẫn lưu và đổi màu được); kênh `object` chỉ nhuộm object tham chiếu thẳng nó; HSV hoãn; ~~`GdImporter` không đổi~~ (đã nhập kênh màu, xem "Cập nhật GdImporter"); `LevelEditorWindow` (cửa sổ Unity Editor) chưa có UI kênh.
- Validator báo Error khi `channel` không hợp lệ (`ColorChannel.HasChannelParam`).
- Test: `Assets/Tests/EditMode/ColorChannelTests.cs`. Phần Game (`TriggerEffects`, `LevelView.Channels`/`TintOf`, `EditorInspector`) chưa được Unity biên dịch để xác minh.

### Ghi chú triển khai E15

- ID mới (chỉ thêm): `Coin = 100`, `CoinUser = 101`, `CollisionBlock = 102`, `TriggerStop = 200`, `TriggerTouch = 204`, `TriggerCollision = 208`. Stop/Touch/Collision là Script trigger; Collision Block thuộc `ObjectCategory.None`, nằm trong `BakedLevel.CollisionBlocks` riêng, đọc hitbox qua `BoundsOf` và bị bỏ qua khi `_hidden`.
- Thứ tự `Step`: `UpdateMoves` → `ProcessSpawns` → `ProcessTouch` → `StepPlayer` → (còn sống) `ProcessCollisions` → `FireXTriggers` → `ProcessSpawns`. Touch và Collision không nằm trong `XTriggers` mà chạy như bộ theo dõi mỗi tick.
- **Stop** (`target`): đóng băng mọi Move đang chạy của group đích tại độ lệch hiện tại (`StopMoves`); các group khác không bị ảnh hưởng.
- **Touch** (`target`, `mode` toggle|spawn, `on`, `delay`, `holdMode`, `dualMode`): kích hoạt khi có cú bấm mới (`Press`) lúc trigger nằm trong tầm nhìn. Core không có camera nên tầm nhìn là hằng số `TouchViewBehind = 6`, `TouchViewAhead = 13` (đơn vị block quanh player) [T]. `holdMode`: thả nút thì áp dụng ngược lại (`_wasHeld` nằm trong snapshot). `dualMode`: chỉ chạy khi đang Dual.
- **Collision** (`blockA`, `blockB`, `target`, `mode`, `on`, `delay`, `onExit`): mã 0 = người chơi, mã khác = Collision Block cùng `blockId` (1..`MaxBlockId` = 999). Kích hoạt một lần lúc bắt đầu chạm; `onExit` = kích hoạt lúc rời. Trạng thái "đang chạm" (`_collInside`) nằm trong snapshot nên Restore không kích hoạt lại. `blockA == blockB` không bao giờ chạm. Collision Block không gây chết.
- **Xu**: `Coin` (bí mật) và `CoinUser` dùng chung `CoinPickup`; trạng thái đã nhặt = `_activated[player][idx]` nên checkpoint tự khôi phục. API: `IsCollected`, `CoinsCollected`, `SecretCoinsCollected`; phát `SimEventType.Coin`. Xu không có `noTouch`.
- Validator (đều là Cảnh báo): Stop/Touch/Collision thiếu `target` hoặc trỏ group rỗng; Collision có `blockA == blockB`, hoặc mã khác 0 không có Collision Block; hơn `MaxSecretCoins = 3` xu bí mật.
- Editor: palette thêm nhóm "Xu", Collision Block trong "Khối đặc biệt (ẩn khi chơi)", Stop/Touch/Collision trong "Trigger" (`EditorPalette`, `LevelEditorWindow`). Hình: vùng màu mờ cho trigger/khối (`ObjectVisuals.Zone`), xu là vòng tròn vàng/trắng, `GameApp.HandleEvents` nháy khi nhặt xu.
- Chưa làm: ~~nhập GD cho các id này~~ (đã làm, xem "Cập nhật GdImporter"); UI đếm xu trên HUD.
- Test: `Assets/Tests/EditMode/TriggerLogicTests.cs` (29 test). `dotnet test`: 374 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip` (mong "25 MB", thông báo ghi "64 MB"). Phần Game/Editor (`ObjectVisuals`, `GameApp`, `LevelEditorWindow`) chưa được Unity biên dịch để xác minh.

### Ghi chú triển khai E16

- ID mới (chỉ thêm): `TriggerRotate = 201`, `TriggerScale = 202`, `TriggerFollow = 203`, `TriggerShake = 209`, đều là Script trigger. `Stop` (200) giờ dừng cả Rotate/Scale/Follow của group đích (`StopMoves` xoá cả `_moves` lẫn `_motions`).
- Thứ tự `Step`: `UpdateMoves` → `UpdateMotions` → `ProcessSpawns` → `ProcessTouch` → `StepPlayer` → ... Trong `UpdateMotions`, Rotate và Scale áp độ biến thiên từng tick (`Ease.Apply`), sau đó Follow chạy để thấy chuyển động mới nhất của group tham chiếu. Mảng tác vụ nới gấp đôi khi đầy, không giới hạn cứng, Step không cấp phát.
- **Rotate** (`target`, `degrees` −36000..36000 mặc định 90, `duration`, `easing`, `center`, `lockRot`): `degrees` theo chiều kim đồng hồ, trong sim `_rot` là ngược chiều kim đồng hồ (radian) nên `Amount = −degrees·π/180`. `center` = group (0 = tâm riêng): tâm quay là trọng tâm group đó, cố định tại lúc kích hoạt; object được quay quanh tâm qua `_offX/_offY` và tự xoay theo. `lockRot` chỉ quay quanh tâm, không tự xoay. Dốc (`Slope`) không tự xoay. [R1] hitbox của object đã xoay là hộp định hướng: `ShapeOf` trả `ShapeKind.Oriented` (AABB trong `Bounds`, kèm `Cos/Sin`); hình tròn chỉ đổi tâm.
- **Scale** (`target`, `factor` 0.1..10, `duration`, `easing`, `center`): chỉ đổi hình vẽ, không đổi hitbox. Lưu dạng ln(factor), `_scale` bị chặn trong [1/16, 16] (`LevelSerializer.MaxScale`). Có `center` thì độ dời cộng thêm `(vị trí − tâm)·(sau/trước − 1)` nên object bị đẩy ra xa hoặc kéo lại gần tâm.
- **Follow** (`target`, `follow`, `xMod`, `yMod`, `duration`): mỗi tick, độ dời của object đầu group `follow` (kể từ tick trước) nhân `xMod`/`yMod` được cộng vào group đích. `duration = 0` = theo tới khi gặp Stop. Group tham chiếu rỗng thì không làm gì.
- **Shake** (`strength` 0..50, `interval`, `duration`): chỉ rung camera, không ảnh hưởng vật lý. `sim.ShakeOffset(out dx, out dy)` là hàm băm tất định của (slot, tick bắt đầu), giữ giá trị trong mỗi `interval` (mặc định 4 tick), biên độ `strength × ShakeAmplitude (0.03)` giảm dần tuyến tính tới 0 khi hết `duration`.
- Snapshot (`Capture/CaptureInto/Restore`) gồm `Motions`, `MotionCount` và trạng thái rung, nên checkpoint khôi phục đúng tác vụ đang chạy.
- Validator (Cảnh báo): `center` (Rotate/Scale) hoặc `follow` trỏ tới group rỗng; Follow thiếu `follow` hoặc `follow` trùng `target`. `EditorQueries.GroupKeys` thêm `center`/`follow` nên `UsedGroups` và `RemapGroups` (dán sang group mới) cập nhật cả hai khoá.
- Game/Editor: `LevelView.ApplyMotion` xoay/phóng sprite theo `RotationOf`/`ScaleOf` (bán kính cắt nở theo scale), `CameraRig.ShakeX/ShakeY` do `GameApp` gán từ `ShakeOffset` trước `Follow` (không áp khi tạm dừng), `TriggerEffects.Reset` xoá rung, palette và vùng màu mờ (`EditorPalette`, `ObjectVisuals.Zone`, `LevelEditorWindow`).
- Chưa làm: ~~nhập GD cho các id này~~ (đã làm, xem "Cập nhật GdImporter"); ~~đường nối trigger tới `center`/`follow` trên canvas editor~~ (đã làm ở E17); `HitboxView` vẫn vẽ hình tĩnh (Move cũng chưa được phản ánh).
- Test: `Assets/Tests/EditMode/MotionTriggerTests.cs` (32 test); `EditorPanelTests` cập nhật số trigger trong palette 10 → 14. `dotnet test`: 406 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip` (mong "25 MB", thông báo ghi "64 MB"). Phần Game/Editor (`LevelView`, `CameraRig`, `TriggerEffects`, `GameApp`, `ObjectVisuals`, `LevelEditorWindow`) chưa được Unity biên dịch để xác minh.

### Ghi chú triển khai E17

- **Select Filter** (`SelectFilter`, Core): tiêu chí `Types` (rỗng = mọi loại), `Layer` (−1 = mọi layer), `Group` (0 = mọi group); `Matches` yêu cầu thoả mọi tiêu chí đang đặt. `OfPaletteGroup(i)` điền sẵn loại của nhóm palette thứ `i`.
- `LevelEditModel.SelectWhere(filter, mode)` với `SelectMode`: `Replace` (thay vùng chọn), `Add` (thêm, không trùng), `Subtract` (bớt object khớp), `Within` (thu hẹp vùng chọn hiện có). Chỉ chọn object sửa được (layer không khoá/ẩn và đúng layer đang sửa); trả về số object đang chọn.
- **Go to Group**: `LevelEditModel.SelectGroup(group, additive)` chọn các thành viên sửa được nhưng trả về **toàn bộ** thành viên để camera căn khung (kể cả object ở layer khoá). Group không có ai → trả danh sách rỗng, UI báo "chưa có object nào".
- **Next Free Group**: `AssignNextFreeGroup()` gán id nhỏ nhất chưa dùng (1..9999, tính cả khoá `target`/`center`/`follow` của trigger) cho cả vùng chọn, undo được. Trả 0 khi không có vùng chọn hoặc mọi object đã đủ `MaxGroupsPerObject = 10`. Nút "+ Group trống" dùng hàm này; ô "Đến group" có thêm nút "Group trống" để điền sẵn id.
- **Đường nối trigger**: `EditorQueries.CollectLinks(level, selection, into, cap = MaxLinks 2000)` trả danh sách `GroupLink { Trigger, Member, Key, Incoming }`. Một lượt duyệt level dựng chỉ mục group → thành viên (không quét O(N) cho từng trigger). *Đi ra*: trigger đang chọn → thành viên của group ở mỗi khoá trong `GroupKeys` (`target`, `center`, `follow`). *Đi vào*: trigger không được chọn mà nhắm vào group của object đang chọn (xem "ai điều khiển object này"). Bỏ qua group ≤ 0 (`center` = 0 là tâm riêng) và trigger tự nối chính nó.
- Canvas (`EditorCanvasView.DrawGroupLinks`): `target` cyan, `center` vàng, `follow` hồng; nối đi vào vẽ mờ hơn (alpha × 0.45). Vẫn bật/tắt bằng `EditorSettings.ShowGroupLinks`.
- Inspector (`EditorInspector`): khối "Lọc chọn" (nút nhóm palette, "Loại đang chọn", "Mọi loại", ô layer, ô group, các nút Chọn/Thêm/Bớt/Thu hẹp/Xóa lọc) hiện ở cả bảng vùng chọn lẫn bảng thông tin level; "Đến group" cũng có ở bảng level.
- Test: `Assets/Tests/EditMode/EditorSelectTests.cs` (20 test). `dotnet test`: 426 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip` (mong "25 MB", thông báo ghi "64 MB"). Phần Game (`EditorInspector`, `EditorCanvasView`) chưa được Unity biên dịch để xác minh.

### Ghi chú triển khai E18

- ID mới (chỉ thêm): `ItemPickup = 103`, `TriggerCount = 205`, `TriggerOnDeath = 206`, `TriggerRandom = 207`. Ba trigger thuộc Script trigger. `BakedLevel` có thêm `Items`, `CountTriggers`, `DeathTriggers`; ba loại này không nằm trong `XTriggers` (`Fire()` bỏ qua Count/OnDeath vì được theo dõi riêng).
- Thứ tự `Step`: ... (còn sống) `ProcessCollisions` → `ProcessCounts` → `FireXTriggers` → `ProcessSpawns`.
- **Item** (`ItemPickup`: `item` 1..`MaxItemId` = 9999, `amount` mặc định 1): nhặt bằng chạm, phát `SimEventType.Item` (`GameApp` nháy như xu), không tính vào `CoinsCollected`. Bộ đếm là giá trị suy ra: `ItemCount(item)` cộng `amount` của các item đã nhặt (`IsCollected`, OR qua các player) nên checkpoint khôi phục tự động, không thêm trạng thái snapshot.
- **Count** (`item`, `target`, `count` mặc định 1, `activate` mặc định true, `spawn`): khi `ItemCount(item) ≥ count` thì chạy đúng một lần. Cờ đã chạy nằm ở `_activated[0][idx]` nên Restore hoàn tác cả hiệu ứng lẫn cờ; nhặt lại thì Count chạy lại. `activate` = hiện/ẩn group đích; `spawn` = `QueueSpawn` group đích (chạy Script trigger bên trong). Thiếu `item` thì không bao giờ kích hoạt.
- **On Death** (`target`, `on` mặc định true, `mode` toggle|spawn): chạy ngay trong `Die` ở lần chết đầu tiên (`Step` thoát sớm khi không còn Running nên không dùng hàng đợi spawn). Mode `spawn` chạy trực tiếp các Script trigger trong group đích. Đây là phần mở rộng so với bản FDD gốc. Restore từ checkpoint hoàn tác hiệu ứng.
- **Random** (`chance` 0..100 mặc định 50, `target1`, `target2`): tất định, không có trạng thái. Lần tung = hàm băm của (`Tick`, chỉ số object, `RandomSeed`): `(h % 10000)/100 < chance`. Chance 0 không bao giờ trúng, 100 luôn trúng. Trúng thì spawn `target1`, trượt thì spawn `target2` (0 = không làm gì). `GameSimulation.RandomSeed` đổi được để thay kết quả; cùng seed + cùng input thì ra cùng kết quả, kể cả sau Restore.
- Validator (Cảnh báo): Count thiếu `item`; Random có `target1`/`target2` trỏ group rỗng hoặc thiếu cả hai (Random không bị báo thiếu `target`). `EditorQueries.GroupKeys` cho Random là `target1`/`target2`, nên đường nối trigger và `RemapGroups` cũng xử lý hai khoá này.
- Editor: palette thêm Item (nhóm "Xu") và ba trigger trong "Trigger" (`EditorPalette`, `LevelEditorWindow`); Item vẽ vòng tròn cyan (`ObjectVisuals`), ba trigger là vùng màu mờ.
- Chưa làm: ~~nhập GD cho các id này~~ (đã làm, xem "Cập nhật GdImporter"); HUD hiển thị bộ đếm item; item chỉ có một lớp ID số (chưa có tên).
- Test: `Assets/Tests/EditMode/CountRandomTests.cs` (kiểm tra đăng ký/schema, cộng item, Count đủ/chưa đủ/activate false/spawn/checkpoint, On Death toggle/spawn/checkpoint, Random chance 0/50/100, target2, tất định từng tick, đổi seed, replay sau checkpoint, validator, serializer); `EditorPanelTests` cập nhật số trigger trong palette 14 → 17. Phần Game/Editor (`GameApp`, `ObjectVisuals`, `LevelEditorWindow`) chưa được Unity biên dịch để xác minh.

### Chia lại tab palette

- **Lỗi có sẵn:** `EditorPaletteView` khai báo cứng 8 tên tab trong khi `EditorPalette.Groups` có 9 nhóm. Tab "Trigger" thực ra hiện nhóm "Xu", còn nhóm Trigger và Trang trí không có tab nào.
- **Sửa:** `EditorPalette.Group` thêm trường `Tab` (nhãn ngắn, vừa nút 84 px). `EditorPaletteView` dựng tab từ "Tất cả" + `Groups[i].Tab`, số hàng tính theo số tab (4 cột), nên tab không thể lệch với nhóm nữa.
- **Tách nhóm Trigger** (17 loại, quá dài cho một tab) thành ba nhóm: "Vận động" (Move, Rotate, Scale, Follow, Stop), "Hiệu ứng" (Color, Alpha, Pulse, Camera, Shake), "Logic" (Toggle, Spawn, Touch, Collision, Count, On Death, Random). Tên nhóm vẫn chứa "Trigger" nên `Search("trigger")` vẫn trả đủ 17.
- **Bố cục 12 tab, 3 hàng:** Tất cả · Khối · Form · Trạng thái / Tốc độ · Pad/Orb · Đặc biệt · Xu/Item / Vận động · Hiệu ứng · Logic · Trang trí.
- `SelectFilter.OfPaletteGroup(i)` và các nút lọc trong inspector đi theo chỉ số nhóm mới, nên có thêm ba nút lọc Trigger thay cho một.
- Test: `Assets/Tests/EditMode/PaletteTabsTests.cs` (nhãn tab ngắn và không trùng, mỗi loại đúng một nhóm, ba nhóm trigger phủ đủ 17, tìm "trigger" vẫn đủ). `dotnet test`: 449 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip`. `EditorPaletteView` chưa được Unity biên dịch để xác minh.

### Khối trang trí kiểu Geometry Dash (110–132)

- **Lý do:** dải 90–99 đã đầy (10 hình nền tảng). Tab Deco của GD có nhiều hình có sẵn theo cỡ và dáng (tấm, cột, dầm, xích, gai trang trí, vòng/bánh răng lớn, quầng sáng), nên thêm dải mới **110–139** (đã dùng 110–132, còn 133–139). ID cũ không đổi.
- **Quy tắc:** `ObjectRegistry.IsDecoration` = 90–99 hoặc 110–139. Mọi nơi dùng nó (`CategoryOf` = None, `ParamSchema` có `color`/`z`/`spin`/`opacity`/`channel`, `LevelBaker` không tính vào điểm cuối, `LevelValidator` không báo trùng, `HitboxView` bỏ qua, `LevelView` vẽ theo `z`) tự áp dụng.
- **Hình:** mỗi loại một sprite riêng `Resources/Sprites/Deco*.png` (23 file), vẽ bằng `Tools/DrawSprites.ps1` đúng tỉ lệ thật (vd `DecoBar` 768x32, `DecoPillarTall` 128x768). PPU = rộng png nên sprite rộng 1 unit; `ObjectVisuals` đặt `Size = (rộng, rộng)` để cao thật = rộng × (cao png / rộng png). Thân màu trắng để tô bằng `color`, chi tiết là lớp tối/trắng trong suốt; `DecoHalo` và `DecoGlowSmall` đã nướng alpha trong PNG. Thiếu PNG thì `SpriteFactory.Load` ném lỗi, nên phải để Unity import đủ file (kể cả `.meta`). Tham số `scale` nhân thêm lên trên cỡ gốc.
- **Danh sách (cỡ gốc, đơn vị ô):**
  - Khối: `DecoSlab` 110 (1×0.5), `DecoSlopeWide` 111 (2×1), `DecoPillar` 112 (0.5×1), `DecoPillarTall` 113 (0.5×3), `DecoBlockBig` 127 (2×2), `DecoBlockMini` 128 (0.5), `DecoSquareBig` 129 (2×2), `DecoTriangleBig` 131 (2×2), `DecoSlopeSmall` 132 (0.5).
  - Nét: `DecoBar` 114 (3×0.12), `DecoBeam` 115 (2×0.25), `DecoChain` 116 (mắt xích, vòng 0.35×0.6), `DecoSpikeTiny` 117 (0.4), `DecoSpikeLow` 118 (1×0.5), `DecoSpikeTall` 119 (0.6×1.5), `DecoArrowLong` 130 (1.5×0.75).
  - Tròn và sáng: `DecoDot` 120 (0.25), `DecoCircleBig` 121 (2), `DecoRingBig` 122 (2), `DecoHalo` 123 (quầng 3×3, mờ 0.5), `DecoGlowSmall` 124 (0.6), `DecoGearBig` 125 (2, quay −90°/s), `DecoGearSmall` 126 (0.5, quay 240°/s).
- **Palette:** ba nhóm mới "Trang trí – khối" (tab "Deco khối"), "Trang trí – nét" ("Deco nét"), "Trang trí – tròn và sáng" ("Deco tròn"); nhóm "Trang trí" gốc giữ nguyên 10 loại. Tổng 13 tab + "Tất cả" = 14, 4 hàng. Tên nhóm vẫn chứa "Trang trí" nên tìm "trang tri" ra cả ba.
- **Chưa làm:** `GdImporter.DecoType` vẫn ánh xạ theo 11 chữ cái hình cũ; chưa chọn biến thể theo cỡ/dáng của object GD. Tab Deco của GD còn nhiều hình đặc thù (chữ, hạt, icon) nằm ngoài phạm vi (§13).
- Test: `DecorationTests` thêm 4 test (ID ổn định và trong dải, không có vai trò gameplay và người chơi xuyên qua, có trong palette với tên và tham số, không kéo dài điểm cuối và không báo trùng khi chồng). `dotnet test`: 453 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip`. `ObjectVisuals` và `EditorPaletteView` chưa được Unity biên dịch để xác minh.

### Ghi chú triển khai E19 (đồng bộ trigger GD)

- **Nguồn:** quét `Press Start Full Fix.gmd`; các chỗ `GdImporter.TryTrigger` đang `Skip`/`Approx` được chuyển sang trigger thật. ID mới (chỉ thêm): `TriggerCameraOffset = 210`, `TriggerCameraStatic = 211`, `TriggerCameraFollow = 212`, `TriggerEnd = 213`, `TriggerPlayerVisible = 214`, `TriggerPlayerTrail = 215`, `TriggerReverse = 216`, `TriggerTeleport = 217`. Cả tám nằm trong Script trigger; palette Trigger có 25 loại (Vận động / Hiệu ứng / Logic).
- **Touch-activated (GD key 11):** mọi trigger có thêm tham số `touch`. Trigger `touch` không chạy theo x mà nổ khi hitbox người chơi chạm hộp 1×1 của nó. Importer đặt `touch=true` khi key 11 bật và không phải `spawnOnly` (key 62; `spawnOnly` thắng). Trigger touch giữ nguyên Y; chỉ trigger theo x mới bị kẹp Y về 0.5.
- **Camera:** Camera Zoom giữ lệch Y hiện tại khi GD không có tham số; Camera Offset (GD 1916) dịch camera theo `offsetX/offsetY`; Static (GD 1914, dùng cho cả Camera Static) đóng băng camera tại vị trí hiện tại hoặc tại group; Follow trả lại bám người chơi. Chỉ là thị giác (`CameraRig`: `ExtraOffsetX`, cờ static/follow, do `TriggerEffects` điều khiển), không đụng snapshot sim.
- **Màu:** `ColorChannel.SpecialIds` thêm P1, P2, 3DL (Line3D) và Lbg bên cạnh Bg/Ground/Line/ObjectColor; Color và Pulse lên các kênh này được nhập thay vì Skip. Pulse có `group` (GD key 52 = 1): tô tạm lên các object của group (fadeIn/hold/fadeOut) thay vì Skip.
- **Move khóa:** `TriggerMove` thêm `lockX`/`lockY` (GD key 58/59): độ dời của group = độ dời người chơi kể từ lúc kích hoạt (trong `Duration`). Gốc người chơi lúc kích hoạt nằm trong snapshot.
- **Trạng thái người chơi (trong sim, vào snapshot):** `End` kết thúc level sau `delay` (`_endTick`); `PlayerVisible` bật/tắt `IconHidden`; `PlayerTrail` đặt `TrailMode`; `Reverse` lật `Direction` như cổng Reverse; `Teleport` chuyển Y người chơi tới group đích. `PlayerView.Render(..., hidden, trailMode)` đọc các cờ.
- **Giả định / Approx (chưa xác minh với GD thật):** key tham số của Camera Static (101, 110, 212); ID Trail 32/33; Teleport chỉ dịch Y (Approx); End nhập với delay 0.
- **Move tới group đích (GD key 100):** `TriggerMove` thêm `dest` (key 71), `center` (key 395, mặc định = group `target`) và `destAxis` (`both`/`x`/`y`, key 101 = 1/2). Khi kích hoạt, sim tính một lần độ dời = vị trí object đầu của `dest` − vị trí object đầu của `center` rồi chạy như Move thường (ghi đè `dx/dy`). Approx: không bám theo `dest` nếu nó đang chuyển động sau đó. `EditorQueries.GroupKeys(Move)` = `target/dest/center` (đổi tên group, validator cảnh báo `dest`/`center` trỏ group rỗng). Importer Skip khi thiếu group đích.
- **Giữ trigger mồ côi (`keepOrphanTriggers`):** `Cleanup` mặc định xoá trigger nhắm group không còn object (vd text 914, deco lạ). Tham số mới `ImportGmd(..., keepOrphanTriggers)` giữ lại những trigger mà group vẫn xuất hiện trong file GD gốc (`Context.RawGroups`); chúng chạy vô hại và validator chỉ cảnh báo. `GdImportWindow` có toggle "Giữ trigger nhắm group chưa nhập được" (mặc định bật; API mặc định tắt). Trên level mẫu: trigger bị bỏ vì group rỗng 121 → 23 (23 còn lại nhắm group không có trong file).
- **Vẫn Skip:** Transition (30), Spawn tạo vòng lặp (32), Don't Fade, Follow Player Y, Animate, các id chưa nhận diện (918, 1584, 1327, 1328). Trigger nhắm text 914 vẫn không có tác dụng vì text chưa được nhập. Particle, text 914 và hiệu ứng nền (thuần thị giác) chưa làm.
- Test: `Assets/Tests/EditMode/GdTriggerParityTests.cs` (20 test: đăng ký/palette, importer cho từng nhóm trên, sim cho touch/End/Reverse/Hide/Trail/Teleport/Move khóa/Move tới đích, trigger mồ côi). Đã cập nhật số liệu trong `ColorChannelTests`, `EditorPanelTests`, `PaletteTabsTests` (17 → 25 trigger) và `TriggerLogicTests`. `dotnet test`: 480/481 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip`; `UnityCompileCheck` 0 lỗi. Chưa chạy EditMode trong Unity, chưa xem Play Mode và chưa chạy bot replay `level_4.replay.json`.

### Cập nhật GdImporter (khớp bộ object hiện tại)

- **Số khoá GD** (key 51 = group đích, 80/95 = block/item, 68–73 = Rotate/Follow...) được nhớ lại, **chưa đối chiếu** với tệp tham chiếu GD vì repo không có; cần thử với vài level thật trước khi tin.
- **Trigger mới** (`TryTrigger`): Stop 1616, Rotate 1346 (`degrees` = key68 + 360·key69, `center` key71, `lockRot` key70), Scale 2067 (`factor` = √(X·Y), báo gần đúng khi X ≠ Y), Follow 1347, Shake 1520, Touch 1595, Collision 1815, Count 1611, On Death 1812, Random 1912 (`chance` ≤ 1 hiểu là tỉ lệ, nhân 100). Touch/Collision/Count/On Death là trigger theo sự kiện nên **không** nhận `spawnOnly` và không báo "kích hoạt khi chạm → theo vị trí". Easing dùng chung `Ease` (key 30: 0 linear, 1 inOut, 2 easeIn, 3 easeOut; key 85 = rate).
- **Vật dụng** (`TryUtility`): xu bí mật 142 → `Coin`, xu người dùng 1329 → `CoinUser` (đã đổi chiều so với bản ghi nhớ ban đầu, đối chiếu với level "Object IDs New" của GD 2.2), orb bật/tắt 1594 → `OrbToggle`, Collision Block 1816 → `CollisionBlock` (1..999), Item 1614 → `ItemPickup`. Xu không áp hộp 40×40 của bảng GD. Orb/pad nhện 3004/3005 đã có trong `Direct`.
- **Kênh màu:** Color 899/29/30 và Pulse 1006 nhắm kênh người dùng (`ChannelParam`); kênh người chơi/kênh đặc biệt khác và Pulse theo group bị bỏ kèm lý do. Trang trí ghi tham số `channel`. Màu gốc của các kênh **đang được dùng** lấy từ header GD vào `LevelData.ChannelColors` (kênh không dùng thì không ghi, giữ JSON nhỏ).
- **Dọn trigger chết:** `Cleanup` dùng `HasLiveTarget` nên Random (không có `target`) không bị xoá khi còn một group đích sống.
- **Vẫn bỏ:** Animate 1585, Reverse 1917, các trigger 2.2 và hiệu ứng chuyển cảnh/vệt (xem bảng `Unsupported`). Chưa ánh xạ id deco GD sang 110–132 (vẫn dùng 10 hình cũ).
- Test: `GdImporterTests` thêm 5 test (Rotate/Scale/Follow/Shake/Stop, trigger sự kiện + Collision Block + Item, xu + orb bật/tắt, kênh màu + màu gốc, Random qua `Cleanup`) và đổi test "trigger bị bỏ" từ Rotate sang Animate. `dotnet test`: 458 qua, 1 lỗi có sẵn `PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip`. `GdImportWindow` (chỉ đổi chữ hướng dẫn) chưa được Unity biên dịch để xác minh.

### Bổ sung object gameplay, giai đoạn 1 (mapping import)

- `Direct` thêm khối chức năng 1755 → `BlockD`, 1813 → `BlockJ`, 1829 → `BlockS`, 1859 → `BlockH`, 2866 → `BlockF`; portal dịch chuyển 2902 → `PortalTeleportIn` (không liên kết, ghép portal ra gần nhất khi bake), 749 và 2064 → `PortalTeleportOut`. 747 vẫn đọc độ lệch Y từ khóa 54.
- `TryUtility`: vật nhặt 1275, 1587, 1589, 1598, 3601 cùng công dụng với Item 1614 nên import thành `ItemPickup` (khóa 80 item, 77 amount). Ổ khóa 1276/1588/1590/1599 chưa import.
- Xu: 142 → `Coin`, 1329 → `CoinUser`. `Unsupported`: gỡ các vật nhặt, đổi nhãn 3610 thành "khối Damage (2.2)" (xử lý ở giai đoạn 2).
### Bổ sung object gameplay, giai đoạn 2 (khối chức năng)

- Type mới (dải 140–149): `BreakableBlock` 141 (Solid; `CheckSolidDeath` ẩn nó khi va ngang thay vì chết, hoàn tác theo cờ ẩn của checkpoint), `ForceBlock` 142 / `ForceCircle` 143 (handler `ForceField`, luôn Multi; đẩy mỗi tick theo hướng "lên" quay theo góc xoay, cường độ `strength` × trọng lực cube, tối đa 50), `DamageBlock` 144 / `DamageCircle` 145 (Hazard hộp/tròn), `ToggleBlock` 146 (handler `TouchToggle`, như orb Toggle nhưng không cần bấm). 140 để dành cho orb teleport.
- Thêm `SimEventType.Special` cho khối lực và khối Toggle. Palette: nhóm "Khối chức năng" (tab "Chức năng"). Import: 143 → `BreakableBlock` (bỏ ghi chú "đổi thành khối thường"), 2069/3645 → `ForceBlock`/`ForceCircle` (lực mặc định, báo gần đúng), 3610/3611 → `DamageBlock`/`DamageCircle`, 3643 → `ToggleBlock`, 3640 → `CollisionBlock` (cùng công dụng nên không tạo type riêng).
- Test: `FunctionalBlockTests` (8 test) và `GdImporterTests.Functional_Blocks_Map_To_New_Types`. EditMode: 499 qua, 2 lỗi như trước.

### Bổ sung object gameplay, giai đoạn 3 (orb teleport)

- `OrbTeleport` 140 (`IsOrb` mở rộng, handler `TeleportOrb`, `IConditionalInteractable`): bấm khi đang chạm thì đặt y của icon bằng y của một object đang hiện trong group `target`, chọn ngẫu nhiên tất định (hash tick, chỉ số orb, hạt giống level, như trigger Random). Group không còn object hiện thì orb không bị tiêu thụ. Chỉ dịch y, x và vận tốc giữ nguyên, giống `TriggerTeleport`. Hỗ trợ `multi`, `reverse`.
- API mới trong `GameSimulation`: `HasLiveGroupMember`, `TeleportToGroupRandom`. Import: GD 3027 → `OrbTeleport` (khóa 51 group đích, 99 multi, 117 reverse), gỡ khỏi `Unsupported`.
- Giới hạn: orb GD gốc có thể dịch cả x; bản này chỉ dịch y để không làm lệch trigger theo x.
- Test: 3 test trong `FunctionalBlockTests` (dịch tới y đích, chọn ngẫu nhiên tất định, group rỗng) và 1 test importer. EditMode: 503 qua, 2 lỗi như trước.

### Bổ sung object gameplay, giai đoạn 4 (trigger điều khiển player)

- Trigger mới (dải 218–221): `TriggerPlayerControl` 218 (`stopJump`: `Step` đưa `TickInput.None` cho form và orb, touch trigger vẫn nhận input thật; `stopMove`: `HorizontalSpeed` = 0), `TriggerGravity` 219 (`factor` 0.1..10 → `GameSimulation.GravityScale`; mọi form dùng `sim.DtG` = `DtY` × hệ số cho phần trọng lực, wave không có trọng lực nên không đổi), `TriggerTimeWarp` 220 (`factor` → `GameSimulation.TimeScale`; chỉ `GameApp.RunTicks` nhân vào thời gian thật, mô phỏng giữ nguyên nên replay/hash không đổi), `TriggerFollowPlayerY` 221 (tác vụ `MotionTask` theo độ dời dọc của icon chính × `yMod`, `duration` 0 = tới khi Stop; nhóm đích thành object động).
- Tham số thêm vào trigger sẵn có: `TriggerStop.mode` = stop | pause | resume (tạm dừng lưu `PauseTick`, tiếp tục dời `StartTick` đúng bằng thời gian đã dừng; áp cho Move, Rotate, Scale, Follow, Follow Player Y); `TriggerCount.instant` và `TriggerCollision.instant` (kiểm tra một lần khi icon đi qua x, đưa vào `XTriggers` thay vì danh sách theo dõi liên tục).
- Trạng thái mới `GravityScale`, `TimeScale`, `JumpDisabled`, `MoveDisabled` được reset trong `Reset` và nằm trong `SimSnapshot`.
- Import: 1932 → Player Control (dừng nhảy mặc định, báo gần đúng), 2066 → Gravity (khóa 148), 1935 → Time Warp (khóa 120), 1814 → Follow Player Y (bỏ tốc độ/độ trễ, báo gần đúng), 1811 → Count instant, 3609 → Collision instant, Stop đọc chế độ ở khóa 580. **Các khóa 148, 120, 580 lấy theo bộ nhớ, chưa đối chiếu với tệp GD thật.**
- Lưu ý: mô phỏng chạy 240 tick/s (không phải 60), nên test dùng tick cho trigger theo x phải tính theo 0.043 block/tick ở tốc độ 1x.
- Test: `PlayerControlTriggerTests` (10 test), `GdImporterTests.Player_Control_Triggers_And_Instant_Variants_Map`; cập nhật số trigger ở `PaletteTabsTests`/`EditorPanelTests` (25 → 29) và schema Stop ở `TriggerLogicTests`. EditMode: 513 qua, 2 lỗi như trước.

### Bổ sung object gameplay, giai đoạn 5 (hệ item)

- Trigger mới (dải 222–225): `TriggerItemEdit` 222 (`item`, `op` = set|add|sub|mul|div, `value`; gồm cả trigger Pickup của GD vì cùng công dụng với phép cộng), `TriggerItemCompare` 223 (`item`, `op` = eq|ne|gt|ge|lt|le, vế phải là `itemB` hoặc hằng `value`; đúng thì spawn `target1`, sai thì `target2`, như Random), `TriggerItemPersistent` 224, `TriggerResetGroup` 225.
- Bộ đếm item = tổng pickup đã nhặt + phần chỉnh tay `_itemBonus` (Item Edit chỉnh phần này sao cho bộ đếm đúng bằng kết quả). `_itemBonus` nằm trong `SimSnapshot`. Count trigger tự dùng được phần chỉnh tay vì chung `ItemCount`.
- Item Persistent: `_itemPersistent` giữ qua `Reset()` / `ResetAt()` (cả phần chỉnh tay lẫn các pickup đã nhặt của item đó), **không** nằm trong snapshot và **không** được `Restore` khôi phục. `ClearPersistentItems()` xóa dấu hiệu; bộ giải hoặc hash cần trạng thái sạch phải gọi hàm này nếu level có Item Persistent.
- Reset Group: ẩn/hiện theo `hidden` ban đầu, về vị trí, góc, cỡ gốc, bỏ cờ đã kích hoạt (orb, xu, pickup dùng lại được), dừng chuyển động đang chạy trên group.
- Import: 1817 và 3619 → Item Edit (chỉ phép cộng), 3620 → Item Compare (so sánh `ge` mặc định), 3641 → Item Persistent, 3618 → Reset Group. Các khóa của GD (80 item, 77 giá trị, 95 itemB, 51 và 71 đích) lấy theo bộ nhớ, **chưa đối chiếu**; các phép toán/so sánh khác của GD chưa đọc, importer báo gần đúng.
- Test: `ItemTriggerTests` (10 test), `GdImporterTests.Item_Triggers_Map_To_Item_Edit_Compare_Persistent_And_Reset`; số trigger trong palette 29 → 33. EditMode: 524 qua, 2 lỗi như trước.

### Bổ sung object gameplay, giai đoạn 6 (thời gian và ngẫu nhiên)

- Trigger mới (dải 226–230): `TriggerTime` 226 (`timer`, `start`, `mult`, `stop`), `TriggerTimeEvent` 227 (`timer`, `time`, `target`, `activate`, `spawn`, `delay`), `TriggerTimeControl` 228 (`timer`, `pause`), `TriggerSequence` 229 (`g1..g6`, `mode` = stop | loop | last, `delay`), `TriggerAdvancedRandom` 230 (`g1..g6`, `w1..w6`, `delay`).
- Bộ đếm giờ chạy theo tick của mô phỏng (`+= TickDt * mult` mỗi tick), không dùng deltaTime thật và không bị Time Warp ảnh hưởng. `Time` bắt đầu hoặc chạy lại bộ đếm; `stop` > 0 thì kẹp đúng tại giờ đó và dừng. `Time Control` chỉ tạm dừng/chạy tiếp bộ đếm đã khởi động, chạy tiếp không làm sống lại bộ đếm đã chạm `stop`.
- Time Event không nằm trong `XTriggers` mà bake vào `Level.TimeEvents`, theo dõi suốt level và chạy đúng một lần khi bộ đếm đạt `time`; `Time` chạy lại bộ đếm sẽ xóa cờ đã chạy của các Time Event cùng `timer` (kích hoạt lần nữa). Cờ này không dùng `return` ở Fire nên không phát Script event.
- Sequence: con trỏ `_seq[idx]` spawn nhóm kế tiếp mỗi lần chạy; hết dãy thì dừng (`stop`), quay về đầu (`loop`) hoặc lặp nhóm cuối (`last`). Advanced Random chọn theo trọng số (`PickWeighted`, trọng số 0 không bao giờ được chọn), kết quả phụ thuộc `RandomSeed`, tick và chỉ số trigger nên tất định. Trạng thái `Timers` và `Seq` nằm trong `SimSnapshot` nên hồi checkpoint phát lại đúng.
- API sim: `TimerValue(id)`, `IsTimerRunning(id)`. Validator cảnh báo Time Event không có Trigger Time cùng `timer`, Sequence/Advanced Random không có group nào hoặc group không tồn tại.
- Import: 3614 → Time, 3615 → Time Event, 3617 → Time Control, 3607 → Sequence, 2068 → Advanced Random (đã bỏ khỏi `Unsupported`). **Các khóa GD (467/469/473/474, 436/437, 152...) lấy theo bộ nhớ, chưa đối chiếu với tệp GD thật.**
- Test: `TimerSequenceTests` (bộ đếm, Time Event, Time Control, Sequence 3 chế độ, Advanced Random, validator, serializer), `DeterminismTests.Timers_And_Advanced_Random_Snapshot_Restore_Continues_Identically`, 2 test trong `GdImporterTests`; số trigger trong palette 33 → 38.

### Bổ sung object gameplay, giai đoạn 7 (chuyển động nâng cao)

- Trigger mới (dải 231–234), cùng tab "Vận động" với Move/Rotate: `TriggerAreaMove` 231 (`target`, `dx`, `dy`, `range`, `duration`), `TriggerAreaRotate` 232 (`target`, `speed`, `range`, `duration`, `center`, `lockRot`), `TriggerAdvancedFollow` 233 (`target`, `follow`, `speed`, `accel`, `range`, `duration`), `TriggerKeyframe` 234 (`target`, `duration`, `easing`, `rate`, `loop`, `x1..y6`; `x1`/`y1` bắt buộc).
- Cả bốn dùng chung hàng đợi `MotionTask` với Move/Rotate/Follow nên Stop/Pause/Resume, Reset Group và `Capture`/`Restore` hoạt động sẵn; group đích được đánh dấu động (`IsMotionTrigger`).
- Area Move: vận tốc (`dx`, `dy`) block/giây, mỗi tick cộng `dx·TickDt·w` với `w = 1 − khoảng cách(icon, object)/range`. `range` 0 = tác dụng đều mọi nơi; ngoài tầm thì đứng yên. `duration` 0 = chạy tới khi gặp Stop. Area Rotate: `speed` độ/giây (dương = chiều kim đồng hồ), cùng trọng số theo khoảng cách; có `center` thì object quay quanh tâm đó, `lockRot` giữ nguyên góc tự xoay.
- Advanced Follow: cả group tịnh tiến về object đầu tiên của group `follow`. `speed` là tốc độ tối đa; `accel` 0 = chạy hết tốc độ ngay, > 0 = tăng dần `accel·dt`. Dừng cách mục tiêu `range` block, không bao giờ vọt qua mục tiêu; khi đang dừng mà `accel` > 0 thì tốc độ về 0.
- Keyframe: `x1..y6` (tối đa 6 điểm) là độ dời **so với vị trí lúc kích hoạt**, đi qua lần lượt từ (0, 0). Easing áp cho cả hành trình (tuyến tính từng đoạn). `loop` đóng đường đi (điểm cuối quay về gốc), lặp mỗi `duration` giây tới khi Stop; không `loop` thì dừng ở điểm cuối. Đường đi là mảng `float[]` bất biến dùng chung nên snapshot chỉ giữ tham chiếu.
- Giới hạn baker: `range` ≤ 500, `speed` ≤ 2000, `accel` ≤ 5000, tọa độ keyframe ≤ ±10000.
- Validator cảnh báo Keyframe thiếu `x1`/`y1`, và các trigger này trỏ tới group không tồn tại như các trigger khác.
- Import: 3006 → Area Move, 3007 → Area Rotate, 3016 → Advanced Follow (đều báo gần đúng); 3033 (Keyframe) **bị bỏ qua** vì đường đi của GD nằm ở các object keyframe riêng, người dùng tạo lại bằng trigger Keyframe của game. **Các khóa GD của Area Move/Rotate/Follow nâng cao lấy theo bộ nhớ (dùng lại khóa của Move/Rotate/Follow), chưa đối chiếu với tệp GD thật.**
- Test: `MotionAdvancedTests` (24 test: id/palette/schema, từng loại, Stop/Pause/Resume, validator, baker), `DeterminismTests.Advanced_Motions_Snapshot_Restore_Continues_Identically`, `GdImporterTests.Area_Motion_And_Advanced_Follow_Map_And_Keyframe_Is_Skipped`; số trigger trong palette 38 → 42. EditMode: 580 qua, 2 lỗi như trước.

- Test: `GdImporterTests` thêm 3 test (khối chức năng, portal dịch chuyển, vật nhặt) và sửa test xu. EditMode: 490 qua, 2 lỗi (`PackageTests.Rejects_Bad_Manifest_Level_And_Truncated_Zip` đã ghi nhận từ trước, `SlopeTests.Slope_Validator_Rejects_Odd_Rotation` chưa xác minh có sẵn hay không).

---

## 13. So sánh với GD: bảng quyết định

| Nhóm | Đã có | Làm | Để sau | Bỏ | Ngoài phạm vi |
|---|---|---|---|---|---|
| Khối, slope, finish | Block, Slab, Slope, SlopeWide, Finish | `skin` (outline/3D/pixel) | Z-layer cho khối | | Chủ đề đồ họa |
| Hazard | Spike, SpikeSmall, Saw, hitbox override | Biến thể bằng `skin` + `hbW…` | Gai chuỗi | Monster gây chết riêng | |
| Portal | 10–17, 20–28, Teleport, Speed, Reverse | | Trigger Teleport/Gravity/Reverse | | |
| Pad | Pink, Yellow, Red, Blue | Spider pad | | Toggle pad (chưa xác minh) | |
| Orb | Pink, Yellow, Red, Blue, Green, Black, 2 Dash | Spider orb, Toggle orb | | | |
| Vật thu thập | | Xu bí mật/người dùng | Key | Pickup item | |
| Trigger | Move, Toggle, Color, Alpha, Pulse, Spawn, Camera | Stop, Touch, Rotate, easing, kênh màu | Scale, Follow, Count, On Death, Random, Collision, Shake | | Shader, Keyframe, Area, Audio, Item đầy đủ |
| Trang trí | 90–99, 110–132, Z-order `B4`…`T3` | | | | Icon, Particle, Text, Custom object |
| Thuộc tính | Group, layer, hidden, opacity | `noTouch`, kênh màu | Parent group, HSV | High Detail, Scale Lock | Don't Enter/Fade (khi chưa có enter effect) |
| Level | StartPos, guideline, bookmark, nhạc | | Dual startpos | | Platformer |
| Editor | Palette, undo, inspector, copy/paste, swipe, template, zip | Select Filter, Go to Group | Đường nối trigger | Warp, Scale XY, Link Controls, Paste State, Build Helper | |

Khác biệt chủ ý so với GD: một giá trị Scale duy nhất; hitbox hộp không xoay tự do ngoài `Rot`; Zone block D/J/S/H/F thay cho một số cờ vật lý của GD; deterministic ở 240 Hz là ràng buộc cứng.
