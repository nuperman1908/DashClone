# Game Design Document — "DashClone" (clone mechanic Geometry Dash)

> Tài liệu liên quan: [TECH_PLAN.md](TECH_PLAN.md) (kiến trúc, quy trình dev, lộ trình).
> Engine: Unity `6000.6.5f1`, URP 2D, Input System `1.20.0`.

## 0. Quy ước độ tin cậy của số liệu

| Nhãn | Ý nghĩa |
|---|---|
| **[V]** | Đã kiểm chứng qua nguồn web (ghi nguồn ở mục 14) |
| **[D]** | Suy ra từ số [V] hoặc từ hằng số tôi nhớ, cần hiệu chỉnh bằng test |
| **[T]** | Giá trị khởi điểm tự chọn, tinh chỉnh khi playtest |

Mọi số **[D]** và **[T]** đều phải nằm trong ScriptableObject để chỉnh không cần sửa code.

---

## 1. Tổng quan

- **Thể loại**: platformer nhịp điệu một nút, tự chạy ngang, chết là bắt đầu lại.
- **Mục tiêu người chơi**: đến cuối level bằng cách tránh chướng ngại, tiến độ tính theo %.
- **Điều khiển**: một nút duy nhất (chuột trái, Space, W, mũi tên lên, chạm màn hình), giữ hoặc bấm tùy mode.
- **Nền tảng**: PC trước, mobile sau.
- **Điểm cốt lõi**: vật lý xác định (deterministic), cho cùng một chuỗi input thì luôn ra cùng một kết quả.
- **Phạm vi pháp lý**: chỉ làm lại cơ chế. Không dùng art, nhạc, tên hay level của Geometry Dash gốc.

### 1.1 Phạm vi

| Trong phạm vi | Ngoài phạm vi (giai đoạn đầu) |
|---|---|
| Classic mode, 8 form, portal, pad, orb, hazard | Platformer mode, Jetpack |
| Level từ file dữ liệu, level editor cơ bản | Online, tài khoản, xếp hạng |
| Practice mode, checkpoint | Hệ thống trigger đầy đủ (chỉ làm tập con) |
| Sửa icon và màu | Shop, thành tựu, vault |

---

## 2. Đơn vị và hệ tọa độ

- **1 block = 1 Unity unit = 30 "GD unit"** **[V]**.
- Trục x hướng sang phải, trục y hướng lên.
- Mọi số vật lý trong tài liệu dùng **block** và **giây**.
- Quy đổi: `GD unit = block × 30`, `block/s = GD unit/s ÷ 30`.
- Level là lưới nguyên. Vị trí object làm tròn theo 1/4 block để dễ đặt (có thể đặt lệch, nhưng đặt trên lưới là mặc định).

---

## 3. Nhân vật (Player)

### 3.1 Kích thước và hitbox

| Thuộc tính | Giá trị | Nhãn |
|---|---|---|
| Hitbox chính (AABB) | 1 × 1 block (30×30 unit) | [V] |
| Hitbox solid (nhỏ, nằm trong hitbox chính) | 0.5 × 0.5 block, chỉnh được | [T] |
| Hitbox xoay (OBB) | Bằng hitbox chính, xoay theo icon | [V] về khái niệm |
| Kích thước mini | 0.5× | [V] |
| Hitbox wave | Nhỏ hơn các mode khác, mini còn nhỏ hơn | [V] |
| Hitbox dốc (slope) | Hình tròn nội tiếp, rất nhỏ ở mode không phải wave | [V] về khái niệm |

- **Y-snap**: người chơi phải cách block trong 24 GD unit (0.8 block) và vận tốc y bằng 0 hoặc hướng về block thì mới đáp lên block **[V]**.
- Dùng hitbox chính cho hazard đặt thẳng, hitbox xoay cho hazard bị xoay, hitbox solid cho block và dốc **[V]**.

### 3.2 Tốc độ ngang

Tốc độ ngang không đổi trong cả level, chỉ speed portal mới đổi **[V]**.

| Cấp | Màu portal | Block/s | Hệ số so với 1x |
|---|---|---|---|
| 0.5x | Vàng | 8.372 | ≈0.807 |
| **1x** | Xanh dương | **10.386** | 1.000 |
| 2x | Xanh lá | 12.914 | ≈1.243 |
| 3x | Hồng | 15.6 | ≈1.502 |
| 4x | Đỏ | 19.2 | ≈1.849 |

### 3.3 Trạng thái

`Alive` → `Dead` → (`Respawning`) → `Alive`, thêm `Completed` khi chạm cột kết thúc. Chết là tức thời, hồi sinh sau khoảng 0.5–1 giây **[T]**.

---

## 4. Vật lý

### 4.1 Nguyên tắc

- **Không dùng Rigidbody2D**. Tự viết vật lý kinematic với tick cố định.
- **Tick vật lý 240 Hz** (4 sub-step × 60 FPS, khớp việc game gốc kiểm tra va chạm 4 lần mỗi frame **[V]**).
- Cùng input và cùng level thì kết quả giống hệt nhau trên mọi máy.
- Mỗi form định nghĩa chiều cao nhảy theo **đỉnh nhảy (apex)**, rồi suy ra vận tốc: `v0 = sqrt(2 · g · apex)`. Cách này giúp chỉnh số dễ theo cảm giác.

### 4.2 Cube (số nền để hiệu chỉnh các form còn lại)

| Tham số | Giá trị | Nhãn |
|---|---|---|
| Apex nhảy thường | 2.1333 block | [V] |
| Giữ nút | **Không** làm nhảy cao hơn: chỉ tự nhảy lại khi chạm đất | [V] |
| Apex mini | 1.3583 | [V] |
| Gravity | 114.98388 block/s² (0.958199 unit/frame²) | [V] |
| Vận tốc nhảy ban đầu | 22.360064 block/s (11.180032 unit/frame); mini × 0.8 | [V] |
| Thời gian trên không | ≈0.43 s (26/60 s, khớp thời gian cube xoay nửa vòng), tức khoảng 4.5 block quãng đường ở 1x. Trục dọc của game gốc chạy ở 0.9 × thời gian (PlayerObject::update) | [V] |
| Vận tốc rơi tối đa | 30 block/s (15 unit/frame) | [V] |

Nguồn: hàm `PlayerObject::updateJump` của game gốc (bản decompile, mục 14). Khi nhảy, game chỉ gán vận tốc `m_yStart = 11.180032` unit/frame một lần (mini × 0.8); trọng lực `0.958199` unit/frame² không đổi dù giữ nút hay không (chỉ robot được bù trọng lực khi giữ). Quy đổi: unit/frame × 60 / 30 = block/s, unit/frame² × 3600 / 30 = block/s².

Vật lý chạy 240 bước/giây và mỗi bước cập nhật vận tốc trước rồi mới cộng vị trí (Euler bán ẩn). Với các hằng số trên, cách này cho apex 2.128 (mini 1.354), khớp số đo 2.1333 (mini 1.3583) ở trên. GD Wiki còn ghi 2.233 cho cú nhảy "duy trì" (mini 1.435 khi nhảy nối tiếp nhanh): chênh lệch 0.1 block đúng bằng quãng đi được trong một bước 1/240 s (22.36 / 240 ≈ 0.093), tức do thời điểm game nhận lần bấm so với bước vật lý, không phải do giữ nút. Bản này dùng một độ cao cho mọi cú nhảy.

Hành vi:
- Chỉ nhảy khi đang chạm đất. Giữ nút thì tự nhảy lại ngay khi chạm đất (auto-jump) **[V]**.
- Khối **J** tắt auto-jump trên khối nằm ngang **[V]**.
- Cube xoay trên không, đáp xuống thì xoay về góc 90° gần nhất (chỉ là hiệu ứng).
- Cube không có trần **[V]**.

### 4.3 Các form khác

| Form | Quy tắc | Số [V] | Số khởi điểm [T] |
|---|---|---|---|
| **Ship** | Giữ nút thì tăng tốc lên, thả thì rơi. Trần cao 10 block | Trần 10. Giữ: gia tốc 0.4×g khi đang lên, 0.5×g khi đang rơi; thả: 0.48×g khi đang lên, 0.32×g khi đang rơi. Vận tốc kẹp trong −12.8…+16 block/s, trừ lúc vừa được pad/orb đẩy (tới khi vận tốc về khoảng này). Mini: gia tốc và giới hạn chia 0.85 | — |
| **Ball** | Bấm để đảo trọng lực, lăn trên sàn hoặc trần. Trần cao 8 block | Trần 8. Gravity 0.6× cube, rơi tối đa 30 block/s (không giới hạn chiều lên). Vận tốc ngay sau khi đảo 6.708 block/s (nhảy cube × 0.5 × 0.6; mini × 0.8) | — |
| **UFO** | Mỗi lần bấm là một hop, bấm được giữa không. Trần cao 10 block | Hop 1.5666 (mini 1.2). Trần 10. Bấm nâng vận tốc lên ít nhất vận tốc hop (không giảm nếu đang lên nhanh hơn). Gravity 0.6× cube khi đang lên, 0.4× khi đang rơi; vận tốc kẹp −12.8…+16 block/s như ship; mini chia 0.85 | — |
| **Wave** | Giữ thì đi chéo lên, thả thì đi chéo xuống, tốc độ dọc = ±tốc độ ngang. Trần cao 10 block | Dốc ±1 (45°), mini ±2 (≈63.435°). Trần 10 | Không có (đã chính xác) |
| **Robot** | Giữ nút để nhảy cao hơn, nhảy lâu hơn. Không trần | Apex tối đa 3.5111 (mini 2.7666). Giữ tối đa 0.25 s (60 bước), khi giữ vận tốc không đổi; trọng lực × 0.9; rơi tối đa 30 block/s | — |
| **Spider** | Bấm để dịch chuyển tức thời tới bề mặt gần nhất phía đối diện rồi đảo trọng lực. Trần cao 9 block | Trần 9. Gravity 0.6× cube, rơi tối đa 30 block/s | Tầm dịch chuyển tối đa = trần |
| **Swing** | Bấm để đảo trọng lực, di chuyển theo đường cong. Trần cao 10 block | Trần 10. Gravity 0.4× cube (mini 0.6×), đảo trọng lực giữ 80% vận tốc, vận tốc dọc tối đa ±16 block/s | — |

- Trần cao ở đây là độ cao vùng chơi khi ở mode có biên; cube và robot không có biên **[V]**.
- **Free Mode** bỏ biên của ship, ball và các mode có biên **[V]**.
- Wave và Swing không dùng trong Platformer Mode **[V]** (ngoài phạm vi giai đoạn đầu).

### 4.4 Quy tắc va chạm

| Va chạm | Kết quả | Nhãn |
|---|---|---|
| Đáp lên mặt trên block | An toàn, đứng được | [V] |
| Chạm cạnh bên block | Chết | [V] |
| Chạm mặt dưới block (không có khối H) | Cube, Robot, Spider: chết | [V] |
| Chạm hazard (spike, saw) | Chết | [V] |
| Chạm khối D bằng wave | An toàn | [V] |
| Kẹt giữa sàn và trần | Chết | [D] |

Hitbox hazard (spike, saw) chỉ bằng một phần sprite, giá trị khởi điểm nằm ở mục 5.1.

---

## 5. Object

### 5.1 Hazard và khối cơ bản

| Object | Mô tả | Hitbox khởi điểm [T] |
|---|---|---|
| **Block** | Khối đặc 1×1. Đứng trên thì an toàn, cạnh bên thì chết | 1×1 (solid) |
| **Slab** | Nửa block | 1×0.5 |
| **Spike** | Gai, có bản thường, nhỏ, ngược, xoay | Rộng ≈0.2, cao ≈0.4, nằm giữa đáy |
| **Saw** | Cưa tròn xoay liên tục, nhiều cỡ | Hình tròn, bán kính ≈ 0.4× bán kính sprite |
| **Slope** | Khối chéo, người chơi trượt hoặc bị bắn lên | Tam giác vuông cạnh 1 hoặc 1×2 |
| **Cột kết thúc** | Chạm là thắng | Vùng kích hoạt rộng |

Các số hitbox này là **[T]**: nguồn tôi đọc không cho kích thước chính xác. Cách chốt: dựng scene thử, chơi thử và chỉnh cho công bằng. Hazard nên cho hitbox nhỏ hơn sprite để người chơi thấy "suýt chết" vẫn qua được.

### 5.2 Portal

| Nhóm | Portal | Màu | Tác dụng | Nhãn |
|---|---|---|---|---|
| **Form** | Cube, Ship, Ball, UFO, Wave, Robot, Spider, Swing | Mỗi form một màu flash (Ship tím, Ball đỏ, UFO vàng, Wave vàng, Robot đỏ, Spider đỏ, Swing vàng) | Đổi form | [V] |
| **Gravity** | Vàng | | Đảo trọng lực | [V] |
| | Xanh dương | | Trọng lực bình thường | [V] |
| | Xanh lá | | Toggle | [V] |
| **Size** | Hồng | | Mini (0.5×) | [V] |
| | Xanh lá | | Cỡ thường | [V] |
| **Mirror** | Cam | | Chạy từ phải sang trái | [V] |
| | Xanh dương | | Trở lại bình thường | [V] |
| **Speed** | Vàng, xanh dương, xanh lá, hồng, đỏ | | 0.5x, 1x, 2x, 3x, 4x (mục 3.2) | [V] |
| **Dual** | Cam | | Tách thành hai icon, trọng lực của icon thứ hai ngược. Một icon chết thì cả hai chết | [V] |
| | Xanh dương | | Gộp lại | [V] |
| **Teleport** | Vào xanh dương, ra cam | | Dịch chuyển theo y (tùy chọn cả x) | [V] |

Khi Dual bật, lưới khóa ở 9 block (10 nếu có ship, UFO, swing hoặc wave) **[V]**.

### 5.3 Pad và orb

| Loại | Pad (chạm là kích hoạt) | Orb (bấm khi đang chạm) | Lực cho cube [V] |
|---|---|---|---|
| Hồng | Lực yếu nhất, thấp hơn nhảy thường một chút | Lực yếu nhất | Pad 16 × 0.65 unit/frame (20.8 block/s); orb m_yStart × 0.72 |
| Vàng | Mạnh hơn nhảy thường | Bằng nhảy thường | Pad 16 × 1 (32 block/s); orb m_yStart × 1 |
| Đỏ | Mạnh nhất | Bằng pad vàng | Pad 16 × 1.25 (40 block/s); orb m_yStart × 1.38 |
| Xanh dương | Đảo trọng lực | Đảo trọng lực | Pad 16 × 0.8, orb m_yStart × 0.8, rồi đảo trọng lực giảm nửa |
| Xanh lá | Không có | Boost như vàng và đảo trọng lực | m_yStart × 1 sau khi đảo (ship 0.7) |
| Đen | Không có | Đẩy mạnh xuống | 15 unit/frame (30 block/s) cố định; ship/wave/swing 14, UFO 14 × 0.8, spider 15 × 1.1 |
| Dash (xanh lá, hồng) | Không có | Bay thẳng theo mũi tên khi giữ nút. Hồng đảo trọng lực | Tốc độ dash ≈ 2× tốc độ ngang [T] |

- **Pad** không phụ thuộc tốc độ. **Orb** dựa trên m_yStart, đổi theo portal tốc độ (0.5x 10.62, 1x 11.18, 2x 11.42, 3x/4x 11.23 unit/frame).
- Hệ số theo form [V]: pad với ball/spider/swing × 0.6; orb với ball/spider × 0.7, swing × 0.6; orb hồng: ship 0.37, UFO 0.42, ball 0.77; orb đỏ: ship 1.0 (mini 1.4), UFO 1.02 (mini 1.36), ball/spider 1.34, robot 1.28; orb vàng với robot 0.9. Mini nhân 0.8 (trừ orb đen).
- bumpMod của pad theo form (suy từ vận tốc pad đo được, chưa có mã gốc): pad hồng ship 0.35, UFO 0.4, ball 0.7; pad đỏ ship 0.63 (mini 0.95), UFO 0.6 (mini 0.98).
- Chỉ pad đỏ, orb đỏ và orb đen bỏ giới hạn vận tốc của ship/UFO (m_isVelocityUncapped); pad/orb khác bị kẹp ngay.
- Khi đang chạm orb, lần bấm dành cho orb: form (UFO, ball, swing...) không tự nhảy/đảo trong tick đó.
- Nguồn: StarryDawn72/open-source-gd-project (`propellPlayer`, `ringJump`, `bumpPlayer`, `flipGravity`, `update`; GD 2.2081, kiểm chứng trong game), camila314/gdp (`updateJump`, `updateTimeMod`), GD-Remake `gd/constants.py`.

Quy tắc chung **[V]**:
- Giữ nút sau khi kích hoạt thì tiếp tục nhảy được.
- Mỗi orb chỉ dùng một lần theo mặc định. Tùy chọn Multi-Activate cho dùng lặp.
- Dash orb: giữ nút thì bay, không giữ nút nhảy tiếp được. Khối **S** dừng dash.
- Tùy chọn **Reverse** cho orb và pad.

### 5.4 Khối đặc biệt (không nhìn thấy khi chơi)

| Khối | Tác dụng | Nhãn |
|---|---|---|
| **D** | Wave chạm vào an toàn | [V] |
| **J** | Tắt auto-jump trên khối ngang | [V] |
| **S** | Dừng dash orb | [V] |
| **H** | Cube, Robot, Spider chạm mặt dưới khối không chết | [V] |
| **F** | Chạm mặt dưới thì đảo trọng lực | [V] |
| **Force block** | Đẩy người chơi với lực đặt trước, vuông hoặc tròn | [V] |

Trong editor các khối này phải hiện ra (đánh dấu), khi chơi thì ẩn.

### 5.5 Trigger (tập con giai đoạn đầu)

Chỉ làm khi cần: Move, Toggle, Color, Alpha, Spawn, Camera, Pulse. Dùng hệ thống **Group ID** (số nguyên) để trigger tìm đúng object.

### 5.6 Trang trí

Object chỉ để vẽ, không va chạm, không ảnh hưởng mô phỏng (id 90–99): ô vuông màu, khối trang trí, hình tròn, vòng tròn, tam giác, dốc, đốm sáng, mũi tên, bánh răng (tự quay), thanh mảnh. Tham số: `color` (#RRGGBB), `z` = lớp vẽ B4..B1 (sau khối) hoặc T1..T3 (trước khối, vẫn sau mặt đất và player), `opacity`, `spin` (độ/giây), `hidden`. Có group như object khác nên Move, Toggle, Alpha, Spawn tác động được.

---

## 6. Chế độ chơi và luồng game

| Chế độ | Mô tả |
|---|---|
| **Normal** | Chơi từ đầu đến cuối, chết thì chơi lại từ đầu |
| **Practice** | Đặt checkpoint thủ công (nút hoặc tự động), chết thì hồi sinh tại checkpoint gần nhất |
| **Level Editor** | Đặt object, test ngay, lưu và nạp level |

Luồng: Menu → Chọn level → Chơi → (Chết → hồi sinh) / (Thắng → màn kết quả) → Menu.

Màn kết quả: phần trăm đạt được, số lần thử (attempt), thời gian.

---

## 7. Camera

- Theo người chơi theo trục x, người chơi nằm ở khoảng 1/3 màn hình tính từ trái.
- Trục y: theo người chơi khi người chơi chạm gần mép, mượt (Easing và Padding, theo cài đặt Free Mode **[V]**).
- Ship, UFO, wave, ball, swing có biên cố định (khóa y theo trần cao ở mục 4.3).
- Mirror portal đảo camera sang trái.
- Cỡ hiển thị: khoảng 18–22 block theo chiều ngang (tùy chỉnh), giữ tỷ lệ khi đổi màn hình.

---

## 8. Level

### 8.1 Cấu trúc

- Level = danh sách object + metadata (tên, nhạc, màu nền, màu sàn, tốc độ ban đầu, form ban đầu).
- Chiều dài tối đa khởi điểm: 20.000 block **[T]**.
- Sàn ở y = 0. Level có thể có trần.
- Mỗi level gắn một bài nhạc, đồng bộ theo thời gian vật lý (không theo thời gian thực).

### 8.2 Dữ liệu object

```
id (int)            : loại object (enum ObjectType)
x, y (float)        : vị trí theo block
rot (float)         : góc xoay (độ)
flipX, flipY (bool)
scale (float)
groupIds (int[])    : dùng cho trigger
params (dictionary) : tham số riêng (vd. dash speed, multi-activate)
```

### 8.3 Level mẫu cho MVP

1. **Level 1 "Học nhảy"**: block, spike, cube, chiều dài ≈ 300 block.
2. **Level 2 "Tốc độ"**: thêm speed portal, pad.
3. **Level 3 "Form"**: ship, ball, UFO, wave.

---

## 9. Giao diện (UI)

- **Menu chính**: Chơi, Level Editor, Cài đặt.
- **HUD khi chơi**: thanh tiến độ (%), số lần thử, nút tạm dừng.
- **Màn tạm dừng**: Tiếp tục, Chơi lại, Practice, Thoát.
- **Màn kết quả**: % đạt được, thời gian, nút chơi lại.
- **Cài đặt**: âm lượng nhạc và hiệu ứng, độ trễ input, hiển thị hitbox (debug).

---

## 10. Âm thanh

- Nhạc nền theo level, đồng bộ theo thời gian vật lý.
- Hiệu ứng: nhảy, chết, đáp, chạm pad/orb, qua portal, thắng.
- Âm lượng nhạc và hiệu ứng tách riêng (AudioMixer).

---

## 11. Art

- Phong cách: hình học đơn giản, màu rõ, tương phản mạnh.
- Mọi sprite do mình tự tạo hoặc dùng asset có giấy phép rõ ràng. Không dùng lại art gốc.
- Nền có thể parallax, màu đổi theo trigger (giai đoạn sau).
- Hiệu ứng: particle khi chết, vệt (trail) của người chơi, pulse theo nhạc (giai đoạn sau).

---

## 12. Tiêu chí chất lượng (đo được)

| Hạng mục | Tiêu chí |
|---|---|
| Tính xác định | Cùng input và cùng level cho cùng kết quả ở 30, 60, 144 FPS |
| Hiệu năng | 60 FPS ổn định trên mobile tầm trung, 0 byte GC alloc trong vòng lặp chơi |
| Độ trễ input | Nút bấm được xử lý trong cùng tick vật lý tiếp theo (≤ 1/240 s) |
| Vật lý cube | Apex nhảy 2.1333 ± 0.01 block (mini 1.3583 ± 0.01); giữ nút cho đúng cùng độ cao |
| Tốc độ | Quãng đường 1 giây ở 1x = 10.386 ± 0.01 block |
| Wave | Góc di chuyển đúng 45° (mini ≈63.435°) |

---

## 13. Rủi ro

| Rủi ro | Giảm thiểu |
|---|---|
| Số liệu [D] và [T] chưa đúng cảm giác | Tất cả nằm trong ScriptableObject, có test hồi quy, chỉnh bằng playtest |
| Vật lý khác nhau theo FPS | Tick cố định 240 Hz, tích lũy thời gian, không dùng `Time.deltaTime` trong vật lý |
| Đồng bộ nhạc lệch | Lấy thời gian từ đồng hồ vật lý, nhạc chỉ phát theo mốc đó |
| Level lớn gây giật | Chia chunk, pool object, chỉ cập nhật object trong vùng nhìn thấy |
| Phạm vi quá rộng | Làm theo lộ trình MVP ở TECH_PLAN.md, trigger và platformer để sau |

---

## 14. Nguồn

- [Portals — GD Wiki (wiki.gg)](https://geometrydash.wiki.gg/wiki/Portals): chiều cao nhảy, trần theo form, tốc độ, quy tắc portal.
- [Advanced Hitboxes — GD Creator School](https://www.gdcreatorschool.com/docs/guides/gameplay-1/advanced-hitboxes/): hitbox 30×30, Y-snap 24 unit, sub-frame.
- [Gameplay Objects — GD Creator School](https://www.gdcreatorschool.com/docs/guides/gameplay-1/gameplay-objects/): orb, pad, khối đặc biệt, portal.
- [camila314/gdp — decompile hàm vật lý của Geometry Dash](https://github.com/camila314/gdp) (`PlayerObject/PlayerObject_updateJump.cpp`, `GJBaseGameLayer/GJBaseGameLayer_update.cpp`): vận tốc nhảy cube, trọng lực, hệ số trọng lực từng form, tốc độ rơi tối đa, robot giữ nút, 240 bước/giây.
- [Speed Portals (blocks/s) — GD Forum](https://gdforum.freeforums.net/thread/69990/happy-geometry-portals-blocks-second): tốc độ block/s.
