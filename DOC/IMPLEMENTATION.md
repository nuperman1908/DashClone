# Triển khai — "DashClone"

> Tài liệu này mô tả những gì đã xây theo [TECH_PLAN.md](TECH_PLAN.md) và [GDD.md](GDD.md), cách chạy,
> và các chỗ lệch so với kế hoạch. Số liệu vật lý vẫn lấy từ GDD; không số nào bị đổi.

## 1. Bắt đầu nhanh

1. Mở dự án bằng Unity `6000.6.5f1`.
2. Menu **DashClone → Setup Project** (chạy lại bao nhiêu lần cũng được). Lệnh này tạo hoặc nối lại:
   URP asset, material sprite, `PhysicsConfig.asset`, `LevelCatalog.asset`, scene `Main` và Build Settings.
3. Mở `Assets/_Project/Scenes/Main.unity`, bấm Play.

Điều khiển: Space / W / ↑ / chuột trái / chạm để nhảy. Esc hoặc P để tạm dừng. Trong practice, Z đặt checkpoint và X xóa checkpoint.

## 2. Trạng thái theo mốc

| Mốc | Trạng thái | Ghi chú |
|---|---|---|
| M0 Khởi tạo | Xong | Git, 5 asmdef, cấu trúc thư mục, `PhysicsConfig` |
| M1 Cube | Xong | Tick 240 Hz, auto-jump, giữ nút nhảy cao hơn, khối J |
| M2 Va chạm | Xong | Block, slab, spike (AABB/OBB), saw (tròn), y-snap 0.8, khối D/H/S/F, kẹt thì chết, vẽ hitbox |
| M3 Level, camera | Xong | JSON → bake → lưới không gian; camera đặt người chơi ở 1/3 màn hình, khóa theo vùng chơi; thanh tiến độ |
| M4 Portal, pad, orb | Xong | Speed, gravity, size, mirror, teleport; 4 pad; 8 orb gồm dash; ưu tiên orb hơn nhảy |
| M5 Form | Xong | Cả 8 form: cube, ship, ball, UFO, wave, robot, spider, swing |
| M6 Dual, practice, editor | Xong | Dual (lưới 9/10 block), checkpoint practice, Level Editor trong Unity Editor |
| M7 Hoàn thiện | Phần lớn | Âm thanh tự sinh đồng bộ đồng hồ vật lý, hiệu ứng, menu, cài đặt. Chưa đo trên mobile (xem mục 6) |
| M8 Mở rộng | Chưa làm | Trigger, Platformer mode, slope |

## 3. Kiến trúc thực tế

```
Assets/_Project/Scripts/
  Core/        DashClone.Core — C# thuần, noEngineReferences = true
    Simulation/  GameSimulation, PlayerState, PhysicsConfig, FixedStepRunner, Replay, LevelSolver
    Forms/       IFormBehaviour + 8 form (FormRegistry)
    Collision/   Vec2, Aabb, Shape (AABB/OBB/tròn, SAT), SpatialGrid (ô 4×4)
    Interaction/ IInteractable: portal, pad, orb, dash orb
    Level/       ObjectType, LevelData, MiniJson, LevelSerializer, LevelBaker, LevelValidator, ObjectRegistry
  Game/        DashClone.Game — MonoBehaviour và view
    Bootstrap/   GameApp (điểm vào), PhysicsConfigAsset, LevelCatalog, GameSettings
    CameraRig/   CameraRig            (xem mục 5: không đặt tên thư mục là "Camera")
    Input/       InputReader
    Views/       SpriteFactory, ObjectVisuals, LevelView (pool), PlayerView, WorldView, HitboxView
    UI/          UIFactory, GameUI (uGUI dựng bằng code)
    Audio/       AudioSystem, MusicSynth
  Editor/      DashClone.Editor — ProjectSetup, LevelEditorWindow, LevelImportValidator, CaptureUtil, TestRunnerBridge
Assets/Tests/EditMode   DashClone.Tests.EditMode (91 test)
Assets/Tests/PlayMode   DashClone.Tests.PlayMode (6 smoke test)
Tools/CoreTests         harness dotnet: chạy test EditMode ngoài Unity (≈0.2 s)
Tools/LevelGen          sinh 3 level mẫu, giải bằng LevelSolver, ghi replay
Tools/UnityCompileCheck kiểm tra biên dịch Game + Editor bằng dotnet với DLL của Unity
```

### Thứ tự một tick (`GameSimulation.Step`)

1. Cập nhật bộ đệm bấm (`PressBuffered`: có lần bấm chưa dùng và nút còn giữ).
2. Form cập nhật vận tốc. Nếu đang chạm orb chưa dùng và có lần bấm chờ, form không nhận nút ở tick này vì orb được ưu tiên.
3. Di chuyển x (tốc độ ngang không đổi), rồi y (tích phân hình thang, chính xác với gia tốc không đổi).
4. Va chạm solid trong hệ trọng lực: y-snap lên mặt block (≤ 0.8 block, vận tốc hướng về block), mặt dưới block (an toàn với ship/ball/UFO/swing hoặc khối H), mặt phẳng sàn/trần của vùng chơi, kẹt thì chết.
5. Chết nếu hitbox solid bên trong (0.5×0.5) chồng lên block (cạnh bên, đâm đầu). Wave dùng hitbox nhỏ riêng và được khối D cứu. Chết nếu chạm hazard.
6. Khối J/S, rồi trigger theo thứ tự (x, chỉ số).
7. Thắng khi x ≥ cột kết thúc. Sự kiện được ghi vào bộ đệm cố định cho Presentation.

`Step` không cấp phát bộ nhớ. Test `Step_Does_Not_Allocate` đo bằng `GC.GetAllocatedBytesForCurrentThread` trong harness dotnet.

## 4. Test

| Bộ | Số test | Chạy |
|---|---|---|
| EditMode | 91 | Unity Test Runner, menu **DashClone → Run Tests → EditMode**, hoặc `dotnet test Tools/CoreTests` |
| PlayMode | 6 | Unity Test Runner, hoặc **DashClone → Run Tests → PlayMode** |

Các test chính (TECH_PLAN 8.1):

| Test | Kết quả đo |
|---|---|
| `Cube_Jump_Apex` / giữ nút | 2.1333 / 2.233 ± 0.05 |
| `Cube_Mini_Jump_Apex` | 1.3583 / 1.435 ± 0.05 |
| `Speed_Distance_In_One_Second` | 0.5x–4x khớp bảng GDD 3.2 ± 0.01 |
| `Wave_Slope` | 45° và 63.435° ± 0.01° |
| `UFO_Hop_Apex`, `Robot_Hold_Apex` | 1.5666 / 1.2 và 3.5111 / 2.7666 ± 0.05 |
| `Ceilings` | Ship 10, Ball 8, UFO 10, Wave 10, Spider 9, Swing 10 |
| `Determinism_*` | Giống hệt nhau ở 30, 60, 144 FPS và khung hình ngẫu nhiên |
| `Collision_*`, khối D/H/J/S | Đáp mặt block, chết cạnh bên, y-snap, kẹt |
| `Level_Replay_Reaches_Finish` | 3 level mẫu thắng bằng replay đã lưu |
| `Level3_Replay_Uses_Every_Form_Section` | Đường thắng đi qua ship, ball, UFO, wave |

PlayMode chạy frame bằng `GameApp.AdvanceFrame(dt)` nên không phụ thuộc tốc độ máy hay việc cửa sổ Unity có đang được focus.

## 5. Chỗ lệch so với TECH_PLAN và lý do

| Kế hoạch | Thực tế | Lý do |
|---|---|---|
| Thư mục `Game/Camera/` | `Game/CameraRig/` | Unity 6.6 không đưa script trong thư mục tên `Camera` vào biên dịch. Đã kiểm chứng: đổi tên thư mục thì file được biên dịch |
| `FormConfig_*.asset` riêng cho từng form | Một `PhysicsConfig.asset`, mỗi form là một mục lồng trong đó | Một chỗ chỉnh duy nhất và dễ sao chép cho mô phỏng. Vẫn chỉnh được trong Inspector |
| Prefab view cho từng object | Sprite sinh bằng code (`SpriteFactory`, `ObjectVisuals`) | Không dùng art gốc (GDD 11), không cần quản lý prefab |
| `id` trong JSON là số | Ghi bằng tên enum (`"Block"`), đọc được cả số lẫn tên | Dễ đọc và dễ diff. Giá trị số trong `ObjectType` vẫn cố định |
| AudioMixer | Hai `AudioSource` (nhạc, hiệu ứng) với âm lượng riêng | Unity không có API công khai để tạo AudioMixer bằng code. Có thể thay sau mà không đổi `AudioSystem` |
| Nhạc theo level | Vòng nhạc 8 ô nhịp tự sinh theo BPM của level | Chưa có nhạc có giấy phép. Nhạc bám đồng hồ vật lý, lệch quá 40 ms thì chỉnh lại |
| "Độ trễ input" (GDD 9) | "Bù trễ âm thanh" ±300 ms | Input đã xử lý ở tick kế tiếp. Phần lệch người chơi cảm nhận được là giữa âm thanh và hình |
| Slope | Chưa làm | Không có trong tiêu chí M2. Để M8 |
| Trigger (GDD 5.5) | Chưa làm | Đúng phạm vi GDD 1.1 |

Một số quy tắc phải tự chọn vì GDD không nói rõ (đều chỉnh được trong `PhysicsConfig` hoặc code tương ứng):

- **Giữ nút khi nhảy cube**: trọng lực giảm trong lúc đi lên và còn giữ nút, sao cho apex = 2.233 với cùng vận tốc ban đầu.
- **Robot**: giữ vận tốc ban đầu tối đa 0.3 s (72 tick) rồi rơi tự do. Vận tốc ban đầu được tính để apex tối đa đúng 3.5111.
- **Vùng chơi của form có biên**: đáy = làm tròn (y portal − cao/2), không thấp hơn sàn. Có thể đặt tay bằng tham số `corridorBottom` của portal.
- **Orb**: kích hoạt khi có một lần bấm chưa dùng mà nút vẫn đang giữ. Vì vậy giữ nút từ cú nhảy trên đất bay vào orb thì không kích hoạt (test `Holding_From_Ground_Jump_Does_Not_Trigger_Orb`).
- **Reverse của pad/orb**: đảo hướng chạy ngang.
- **Dash orb**: tốc độ ngang giữ nguyên để không lệch nhạc. Vận tốc dọc = sin(góc) × 2 × tốc độ ngang.

## 6. Việc còn lại và giới hạn đã biết

- **Hiệu năng mobile (GDD 12)** chưa đo trên thiết bị. `Step` đã 0 byte cấp phát. View dùng pool, và HUD lưu sẵn chuỗi số để không cấp phát mỗi frame. Cần chạy Profiler và Project Auditor trên máy thật.
- **Input** được đọc mỗi frame. Lần bấm được giao cho tick đầu tiên sau frame đó (trễ ≤ 1 frame). Có thể dùng timestamp sự kiện của Input System nếu cần chính xác tới từng tick.
- **Bộ giải level** tìm kiếm theo chiều sâu với quyết định mỗi 6 tick. Nó chứng minh level *có* đường thắng, không đánh giá độ khó. Độ khó cần playtest.
- Số [T] (hitbox hazard, lực pad/orb, gia tốc ship…) vẫn là giá trị khởi điểm của GDD và chưa được playtest để chỉnh.
- Level Editor chạy trong Unity Editor, chưa có editor trong game (M8 theo TECH_PLAN 11).

## 7. Công cụ

| Lệnh | Tác dụng |
|---|---|
| **DashClone → Setup Project** | Dựng lại URP, asset dữ liệu, scene, build settings |
| **DashClone → Level Editor** (Ctrl+Shift+L) | Đặt, xóa, xoay object trong Scene view; sửa metadata; kiểm tra; giải thử; "Test từ đây" |
| **DashClone → Validate All Levels** | Kiểm tra mọi file trong `Data/Levels` (cũng chạy tự động khi import) |
| **DashClone → Solve Levels** | Sinh lại replay thắng cho mọi level |
| `dotnet test Tools/CoreTests` | Test Core ngoài Unity |
| `dotnet run --project Tools/LevelGen -c Release` | Sinh lại 3 level mẫu và replay. Báo lỗi nếu level không giải được hoặc đường thắng bỏ qua form bắt buộc |
| `dotnet build Tools/UnityCompileCheck` | Kiểm tra biên dịch Game + Editor nhanh (cần Unity đã mở dự án một lần) |
