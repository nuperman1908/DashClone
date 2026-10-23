# Kế hoạch kỹ thuật và phương pháp dev — "DashClone"

> Đi kèm [GDD.md](GDD.md). Mọi số vật lý và quy tắc game lấy từ GDD, tài liệu này chỉ nói **cách xây**.
> Hiện trạng triển khai, cách chạy và các chỗ lệch kế hoạch: [IMPLEMENTATION.md](IMPLEMENTATION.md).
> Môi trường: Unity `6000.6.5f1`, URP 2D (`17.6.0`), Input System `1.20.0`.

## 1. Quyết định then chốt

| # | Quyết định | Lý do |
|---|---|---|
| 1 | **Tự viết vật lý kinematic, không dùng Rigidbody2D / Physics2D** | Game gốc cần vật lý xác định tuyệt đối. Rigidbody2D phụ thuộc solver, khó khớp apex 2.1333 block và khó tái lập |
| 2 | **Tách Simulation (logic thuần C#) khỏi Presentation (Unity)** | Test EditMode chạy nhanh, không cần Play mode. Dễ làm replay và practice mode |
| 3 | **Tick cố định 240 Hz, render nội suy** | Cùng kết quả ở mọi FPS. Khớp 4 sub-frame của game gốc |
| 4 | **Dữ liệu điều khiển (data-driven)**: tham số vật lý trong ScriptableObject, level trong file | Chỉnh cảm giác không cần biên dịch lại |
| 5 | **Mỗi form là một class riêng theo Strategy (`IFormBehaviour`)** | Thêm form mới không đụng form cũ |
| 6 | **Object tương tác theo Registry + interface** (`IHazard`, `ISolid`, `IInteractable`) | Thêm portal, pad, orb mới chỉ cần thêm một class |
| 7 | **Không cấp phát bộ nhớ trong vòng lặp chơi** (struct, mảng cố định, pool) | Tránh GC spike gây giật |
| 8 | **Test trước cho vật lý** (apex, tốc độ, wave 45°…) | Số liệu [D] và [T] trong GDD cần được khóa bằng test hồi quy |

---

## 2. Kiến trúc

```
┌────────────────────────── Presentation (Unity, MonoBehaviour) ──────────────────────────┐
│  InputReader → (tick, pressed)   CameraRig   PlayerView   ObjectViews(pool)   HUD/Audio │
└───────────────▲──────────────────────────────────────────────────────┬──────────────────┘
                │ đọc snapshot (nội suy)                                │ gửi input theo tick
┌───────────────┴───────────────────── Simulation (C# thuần) ──────────▼──────────────────┐
│  GameSimulation.Step(input)  →  PlayerState, World (spatial grid), Events               │
│    ├─ IFormBehaviour: Cube, Ship, Ball, UFO, Wave, Robot, Spider, Swing                  │
│    ├─ CollisionSystem (AABB, OBB, slope, y-snap)                                         │
│    ├─ InteractionSystem (portal, pad, orb, trigger)                                      │
│    └─ Rules (death, win, checkpoint)                                                     │
└───────────────▲──────────────────────────────────────────────────────────────────────────┘
                │ nạp
┌───────────────┴─────────── Data ──────────────────────────────────────────────────────────┐
│  PhysicsConfig (SO)   FormConfig (SO)   LevelData (JSON → baked)   ObjectDefinition (SO) │
└───────────────────────────────────────────────────────────────────────────────────────────┘
```

### 2.1 Assembly (asmdef)

| Assembly | Phụ thuộc | Nội dung |
|---|---|---|
| `DashClone.Core` | Không (chỉ `System`) | Simulation, form, va chạm, level data. **Không dùng `UnityEngine`** |
| `DashClone.Game` | `Core`, Unity, Input System | MonoBehaviour, view, camera, audio, UI |
| `DashClone.Editor` | `Core`, `Game` | Level editor, import level, công cụ debug |
| `DashClone.Tests.EditMode` | `Core` (và `Game` khi cần) | Test vật lý, level, va chạm |
| `DashClone.Tests.PlayMode` | `Game` | Smoke test chơi thử một level |

Dùng struct nhỏ riêng cho vector (`float2`-kiểu) trong Core, hoặc `Unity.Mathematics` nếu chấp nhận phụ thuộc. Mặc định: **không phụ thuộc** để Core chạy ngoài Unity.

### 2.2 Cấu trúc thư mục

```
Assets/
  _Project/
    Scripts/
      Core/           (asmdef DashClone.Core)
        Simulation/   GameSimulation, PlayerState, TickInput
        Forms/        IFormBehaviour, CubeForm, ShipForm, ...
        Collision/    Aabb, Obb, SpatialGrid, CollisionSystem
        Interaction/  Portals, Pads, Orbs, Triggers
        Level/        LevelData, ObjectType, LevelLoader
      Game/           (asmdef DashClone.Game)
        Input/  CameraRig/  Views/  UI/  Audio/  Bootstrap/   (không đặt tên thư mục "Camera": Unity 6.6 bỏ qua script trong đó)
      Editor/         (asmdef DashClone.Editor)
    Data/
      Physics/        PhysicsConfig.asset, FormConfig_*.asset
      Levels/         level_01.json ...
    Art/  Audio/  Prefabs/  Scenes/
  Tests/
    EditMode/  PlayMode/
DOC/                  GDD.md, TECH_PLAN.md
```

`DOC/` nằm ngoài `Assets/` nên Unity không import.

---

## 3. Vòng lặp mô phỏng

```
// Trong Game, mỗi frame:
accumulator += min(Time.unscaledDeltaTime, 0.1f);       // chặn spiral of death
while (accumulator >= TICK):                             // TICK = 1/240
    input = inputBuffer.Dequeue(tick)                    // (pressed, justPressed, justReleased)
    sim.Step(input);                                     // tất định
    accumulator -= TICK;
alpha = accumulator / TICK;
view.Render(sim.Previous, sim.Current, alpha);           // nội suy vị trí
```

### Thứ tự trong `GameSimulation.Step`

1. Cập nhật input (nhận `justPressed`, `held`).
2. Form cập nhật vận tốc (`IFormBehaviour.UpdateVelocity`).
3. Di chuyển trục x (tốc độ ngang không đổi), kiểm tra va chạm. Chạm cạnh bên solid thì chết.
4. Di chuyển trục y, kiểm tra va chạm, áp dụng y-snap (24 GD unit = 0.8 block).
5. Hazard (hitbox chính hoặc xoay): chết nếu chạm.
6. Portal, pad, orb, trigger: xử lý theo thứ tự cố định (theo x rồi theo id) để tất định.
7. Quy tắc thắng, checkpoint.
8. Phát sự kiện (`PlayerDied`, `PortalEntered`…) cho Presentation, không gọi Unity API từ Core.

### Quy tắc tất định
- Không dùng `float` phụ thuộc thứ tự tính toán khác nhau giữa máy. Chốt thứ tự và chỉ dùng `float` (hoặc `fixed-point` nếu cần replay xuyên nền tảng).
- Không dùng `UnityEngine.Random`, `Time.deltaTime`, hay dictionary duyệt theo thứ tự không cố định trong Simulation.
- Input ghi theo **số tick** chứ không theo giờ thực.

---

## 4. Va chạm

| Thành phần | Thiết kế |
|---|---|
| Lưu object | Lưới không gian (spatial hash) theo ô 4×4 block, mỗi ô chứa danh sách chỉ số |
| Truy vấn | Chỉ lấy object trong AABB của người chơi mở rộng một chút |
| Solid (block, slab) | AABB vs AABB, tách trục x và y |
| Hazard | AABB nhỏ (hitbox khởi điểm trong GDD 5.1), OBB nếu object xoay |
| Slope | Hình tam giác, kiểm tra với hitbox slope (tròn nhỏ) |
| Saw | Đường tròn vs AABB |
| Y-snap | Nếu vận tốc y ≤ 0 (hoặc hướng về block) và khoảng cách ≤ 0.8 block thì đặt người chơi lên mặt block |
| Debug | Vẽ gizmo hitbox bằng cờ `ShowHitboxes` |

---

## 5. Cách thêm tính năng

### Thêm một form mới
1. Tạo `XxxForm : IFormBehaviour` trong `Core/Forms/`.
2. Tạo `FormConfig_Xxx.asset` chứa số (apex, gravity, trần).
3. Đăng ký trong `FormRegistry`.
4. Viết test cho các số trong GDD 4.3.

### Thêm một object tương tác
1. Thêm giá trị vào `ObjectType`.
2. Tạo class implement `IInteractable` (hoặc `IHazard`/`ISolid`).
3. Đăng ký trong `ObjectRegistry` kèm prefab view.
4. Thêm vào palette của level editor.

---

## 6. Level

- **Định dạng nguồn**: JSON (dễ đọc, dễ diff), mỗi object theo schema ở GDD 8.2.
- **Bake**: khi import, `LevelBaker` sắp xếp object theo x, gán chỉ số, dựng spatial grid, lưu vào `ScriptableObject` hoặc binary.
- **Runtime**: view chỉ tạo object trong cửa sổ camera ± 2 chunk, dùng **pool** (không `Instantiate`/`Destroy` lúc chơi).
- **Editor**: scene editor đặt object trên lưới (snap 0.25 block), nút "Test từ đây", lưu thành JSON.
- **Kiểm tra hợp lệ** khi import: không object trùng vị trí vô nghĩa, có điểm bắt đầu, có cột kết thúc.

---

## 7. Hiệu năng

| Hạng mục | Biện pháp |
|---|---|
| GC | Struct cho state, mảng tái sử dụng, không LINQ, không `foreach` trên `List` trong Simulation |
| Draw call | Sprite atlas, SRP Batcher, gộp theo chunk |
| Object | Pool, tắt object ngoài màn hình |
| Particle | Giới hạn số lượng, pool |
| Đo | Unity Profiler và Project Auditor (đã có trong dự án) kiểm tra sau mỗi mốc |

---

## 8. Test

### 8.1 EditMode (nhanh, chạy trong CI)

| Test | Điều kiện đạt |
|---|---|
| `Cube_Jump_Apex` | Apex nhảy 2.1333 ± 0.01 block; `Cube_Holding_Does_Not_Jump_Higher`: giữ nút cho đúng cùng độ cao |
| `Cube_Mini_Jump_Apex` | 1.3583 ± 0.01 |
| `Speed_1x_Distance` | Sau 1 giây đi 10.386 ± 0.01 block, cùng kiểm tra cho 0.5x, 2x, 3x, 4x |
| `Wave_Slope` | Góc 45°, mini ≈63.435° |
| `UFO_Hop_Apex` | 1.5666 (mini 1.2) ± 0.05 |
| `Robot_Hold_Apex` | Tối đa 3.5111 (mini 2.7666) ± 0.05 |
| `Ceilings` | Ship 10, Ball 8, UFO 10, Spider 9, Swing 10 |
| `Determinism` | Chạy cùng chuỗi input ở 3 mức tick bù thời gian khác nhau ra cùng kết quả |
| `Collision_*` | Đáp lên block, chết ở cạnh bên, y-snap trong 0.8 block, khối D, H, J, S |
| `Level_Loader` | Nạp JSON đúng số object, sắp xếp đúng |

### 8.2 PlayMode
- Smoke test: nạp level mẫu, tự chơi bằng chuỗi input đã ghi, đạt tới cột kết thúc.
- Kiểm tra không có cảnh báo, không lỗi console.

### 8.3 Replay
Ghi `(tick, pressed)` của mỗi lượt chơi. Dùng làm test hồi quy (chạy lại và so sánh vị trí cuối) và làm nền cho practice mode.

---

## 9. Quy trình làm việc

1. **Git ngay từ đầu**: `git init`, dùng `.gitignore` chuẩn của Unity (bỏ `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `.vs/`). Thư mục hiện tại chưa phải repo git.
2. **Nhánh nhỏ theo mốc** (`m1-cube-physics`, …), mỗi mốc có tiêu chí hoàn thành bên dưới.
3. **Làm theo thứ tự: test → Core → Game**. Mỗi tính năng bắt đầu từ test cho số liệu trong GDD.
4. **Cấu hình trước, mã sau**: số mới nào thêm vào ScriptableObject trước.
5. **Mỗi mốc kết thúc bằng**: test xanh, chạy thử trong Unity, kiểm tra console sạch, cập nhật GDD nếu số đổi.
6. **Hiệu chỉnh số [D] và [T]**: ghi lại số cuối cùng và lý do vào GDD (đổi nhãn sang [V] nếu tự đo được hoặc có nguồn).
7. **Ghi nhớ giới hạn**: không thêm tính năng ngoài phạm vi GDD 1.1 trước khi MVP xong.

---

## 10. Lộ trình (milestone)

| Mốc | Nội dung | Tiêu chí hoàn thành |
|---|---|---|
| **M0** Khởi tạo | Git, asmdef, cấu trúc thư mục, scene trống, `PhysicsConfig` | Biên dịch sạch, test mẫu chạy được |
| **M1** Cube cơ bản | Tick 240 Hz, tốc độ ngang, nhảy, sàn, giữ nút auto-jump | Test `Cube_Jump_Apex`, `Speed_1x_Distance`, `Determinism` đạt |
| **M2** Va chạm | Block, spike, saw, slab, y-snap, chết và hồi sinh | Test `Collision_*` đạt, hiện hitbox được |
| **M3** Level và camera | Nạp level JSON, camera theo, cột kết thúc, thanh tiến độ | Chơi hết Level 1 mẫu |
| **M4** Portal và pad/orb | Speed, gravity, size, mirror, các pad và orb chính | Level 2 chơi được, test các số tốc độ và lực |
| **M5** Các form | Ship, Ball, UFO, Wave, rồi Robot, Spider, Swing | Test apex, trần, wave theo GDD; Level 3 chơi được |
| **M6** Dual, practice, editor | Dual, checkpoint, level editor cơ bản | Tạo và lưu level từ editor rồi chơi lại được |
| **M7** Hoàn thiện | Âm thanh đồng bộ, hiệu ứng, UI, menu, tối ưu | Đạt tiêu chí chất lượng ở GDD mục 12 |
| **M8** Mở rộng (tùy chọn) | Trigger nâng cao, Platformer mode, mobile | Theo nhu cầu |

Làm tuần tự M0 → M7 cho MVP. Mỗi mốc nên đủ nhỏ để xong trong vài ngày.

---

## 11. Việc cần quyết định sớm

| Câu hỏi | Gợi ý |
|---|---|
| Có cần replay xuyên nền tảng (fixed-point)? | Chưa cần. Dùng `float` và chốt thứ tự tính. Làm fixed-point nếu sau này có bảng xếp hạng |
| Dùng `Unity.Mathematics` trong Core? | Không, để Core chạy ngoài Unity và dễ test |
| Level editor trong Unity Editor hay ngay trong game? | Trong Unity Editor trước (rẻ hơn), editor trong game ở M8 |
| Đơn vị nhạc | Đồng bộ theo tick vật lý, nhạc chỉ là đầu ra |
