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
| M1 Cube | Xong | Tick 240 Hz, auto-jump (giữ nút không nhảy cao hơn), khối J |
| M2 Va chạm | Xong | Block, slab, spike (AABB/OBB), saw (tròn), y-snap 0.8, khối D/H/S/F, kẹt thì chết, vẽ hitbox |
| M3 Level, camera | Xong | JSON → bake → lưới không gian; camera đặt người chơi ở 1/3 màn hình, khóa theo vùng chơi; thanh tiến độ |
| M4 Portal, pad, orb | Xong | Speed, gravity, size, mirror, teleport; 4 pad; 8 orb gồm dash; ưu tiên orb hơn nhảy |
| M5 Form | Xong | Cả 8 form: cube, ship, ball, UFO, wave, robot, spider, swing |
| M6 Dual, practice, editor | Xong | Dual (lưới 9/10 block), checkpoint practice, Level Editor trong Unity Editor |
| M7 Hoàn thiện | Phần lớn | Âm thanh tự sinh đồng bộ đồng hồ vật lý, hiệu ứng, menu, cài đặt. 0 byte GC đã đo bằng Profiler trong Editor; chưa đo trên mobile (xem mục 6) |
| M8 Mở rộng | Một phần | Slope 1×1 và 2×1; trigger tập con (Move, Toggle, Spawn, Color, Alpha, Pulse, Camera); input theo timestamp. Level 4 "Sân thử" dùng đủ mọi object; nhạc riêng cho từng level (`song`, `songOffset`); mô hình chỉnh sửa dùng chung `Core/Editing` (undo theo lệnh). Chưa làm: Platformer mode, mobile, editor trong game |

## 3. Kiến trúc thực tế

```
Assets/_Project/Scripts/
  Core/        DashClone.Core — C# thuần, noEngineReferences = true
    Simulation/  GameSimulation, PlayerState, PhysicsConfig, FixedStepRunner, Replay, LevelSolver
    Forms/       IFormBehaviour + 8 form (FormRegistry)
    Collision/   Vec2, Aabb, Shape (AABB/OBB/tròn, SAT), SpatialGrid (ô 4×4)
    Interaction/ IInteractable: portal, pad, orb, dash orb
    Level/       ObjectType, LevelData, MiniJson, LevelSerializer, LevelBaker, LevelValidator, ObjectRegistry
    Editing/     LevelEditModel, EditHistory, EditCommand (+ các lệnh), ParamSchema, EditorQueries — dùng chung cho cửa sổ Unity Editor và editor trong game;
                 UserLevelStore (level người dùng), EditorToolController + EditorViewport + EditorPalette (công cụ, camera của editor trong game)
  Game/        DashClone.Game — MonoBehaviour và view
    Bootstrap/   GameApp (điểm vào), PhysicsConfigAsset, LevelCatalog, GameSettings
    CameraRig/   CameraRig            (xem mục 5: không đặt tên thư mục là "Camera")
    Input/       InputReader
    Views/       SpriteFactory, ObjectVisuals, LevelView (pool), PlayerView, WorldView, HitboxView
    UI/          UIFactory, GameUI (uGUI dựng bằng code)
    LevelEditing/ EditorController, EditorInput, EditorCamera, EditorCanvasView, EditorUI (editor trong game; không đặt tên "Editor" vì đó là thư mục đặc biệt của Unity)
    Audio/       AudioSystem, MusicSynth
  Editor/      DashClone.Editor — ProjectSetup, LevelEditorWindow, LevelImportValidator, CaptureUtil, TestRunnerBridge
Assets/Tests/EditMode   DashClone.Tests.EditMode (143 test, gồm 22 test mô hình chỉnh sửa)
Assets/Tests/PlayMode   DashClone.Tests.PlayMode (21 test: smoke, cấp phát GC, input)
Tools/CoreTests         harness dotnet: chạy test EditMode ngoài Unity (≈0.2 s)
Tools/LevelGen          sinh 3 level mẫu, giải bằng LevelSolver, ghi replay
Tools/UnityCompileCheck kiểm tra biên dịch Game + Editor bằng dotnet với DLL của Unity
```

### Thứ tự một tick (`GameSimulation.Step`)

1. Cập nhật bộ đệm bấm (`PressBuffered`: có lần bấm chưa dùng và nút còn giữ).
2. Form cập nhật vận tốc. Nếu đang chạm orb chưa dùng và có lần bấm chờ, form không nhận nút ở tick này vì orb được ưu tiên.
3. Di chuyển x (tốc độ ngang không đổi), rồi y bằng vận tốc vừa cập nhật (Euler bán ẩn, cùng thứ tự với `PlayerObject::updateJump` của game gốc).
4. Va chạm solid trong hệ trọng lực: y-snap lên mặt block (≤ 0.8 block, vận tốc hướng về block), mặt dưới block (an toàn với ship/ball/UFO/swing hoặc khối H), mặt phẳng sàn/trần của vùng chơi, kẹt thì chết.
5. Chết nếu hitbox solid bên trong (0.5×0.5) chồng lên block (cạnh bên, đâm đầu). Wave dùng hitbox nhỏ riêng và được khối D cứu. Chết nếu chạm hazard.
6. Khối J/S, rồi trigger theo thứ tự (x, chỉ số).
7. Thắng khi x ≥ cột kết thúc. Sự kiện được ghi vào bộ đệm cố định cho Presentation.

`Step` không cấp phát bộ nhớ. Test `Step_Does_Not_Allocate` đo bằng `GC.GetAllocatedBytesForCurrentThread` trong harness dotnet.

## 4. Test

| Bộ | Số test | Chạy |
|---|---|---|
| EditMode | 118 | Unity Test Runner, menu **DashClone → Run Tests → EditMode**, hoặc `dotnet test Tools/CoreTests` |
| PlayMode | 15 | Unity Test Runner, hoặc **DashClone → Run Tests → PlayMode** |

Các test chính (TECH_PLAN 8.1):

| Test | Kết quả đo |
|---|---|
| `Cube_Jump_Apex` / `Cube_Holding_Does_Not_Jump_Higher` | 2.128 (đo 2.1333 ± 0.01); giữ nút = bấm |
| `Cube_Mini_Jump_Apex` | 1.354 (đo 1.3583 ± 0.01) |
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
| Nhạc theo level | Mặc định là vòng nhạc 8 ô nhịp tự sinh theo BPM. Level có `song` thì nạp `Resources/Music/<song>` và dùng `songOffset` (giây của bài tại t = 0; dương bỏ đoạn đầu, âm cho nhạc vào trễ). Bài thật không lặp lại khi hết | Chưa có nhạc có giấy phép nên bài thật do người dùng tự nhập (cửa sổ Level Editor). Nhạc bám đồng hồ vật lý, lệch quá 40 ms thì chỉnh lại |
| "Độ trễ input" (GDD 9) | "Bù trễ âm thanh" ±300 ms | Input đã xử lý ở tick kế tiếp. Phần lệch người chơi cảm nhận được là giữa âm thanh và hình |

Một số quy tắc phải tự chọn vì GDD không nói rõ (đều chỉnh được trong `PhysicsConfig` hoặc code tương ứng):

- **Giữ nút khi nhảy cube**: không ảnh hưởng độ cao (như game gốc); giữ nút chỉ để tự nhảy lại khi chạm đất. Số 2.233 trên GD Wiki là chênh lệch một bước 1/240 s, xem GDD 4.2.
- **Robot**: giữ vận tốc ban đầu tối đa 0.25 s (60 tick, theo decompile) rồi rơi với trọng lực × 0.9. Vận tốc ban đầu được tính để apex tối đa đúng 3.5111 (ra ≈11.5 block/s, gần 0.5 × 22.36 của game gốc).
- **Hằng số lấy từ decompile** (GDD 14): vận tốc nhảy, trọng lực, rơi tối đa 30 block/s, hệ số trọng lực ball/spider 0.6, robot 0.9, swing 0.4 (mini 0.6). Ship, UFO, lực pad/orb vẫn là số [T].
- **Vùng chơi của form có biên**: đáy = làm tròn (y portal − cao/2), không thấp hơn sàn. Có thể đặt tay bằng tham số `corridorBottom` của portal.
- **Orb**: kích hoạt khi có một lần bấm chưa dùng mà nút vẫn đang giữ. Vì vậy giữ nút từ cú nhảy trên đất bay vào orb thì không kích hoạt (test `Holding_From_Ground_Jump_Does_Not_Trigger_Orb`).
- **Reverse của pad/orb**: đảo hướng chạy ngang.
- **Dash orb**: tốc độ ngang giữ nguyên để không lệch nhạc. Vận tốc dọc = sin(góc) × 2 × tốc độ ngang.

## 6. Việc còn lại và giới hạn đã biết

- **Hiệu năng mobile (GDD 12)** chưa đo trên thiết bị. Trong Editor, vòng chơi đo được 0 byte cấp phát (mục 8). Cần chạy Profiler và Project Auditor trên máy thật.
- Package `com.unity.2d.animation` (có sẵn trong template, dự án không dùng) cấp phát 32 B mỗi frame trong `DeformationManager.LateUpdate`. Gỡ package này (cùng `2d.psdimporter`, `2d.aseprite` phụ thuộc nó) thì hết; chưa gỡ vì là quyết định về phụ thuộc của dự án.
- Moving platform không chở người chơi: block do trigger Move dời đi va chạm đúng vị trí mới nhưng không kéo người chơi đứng trên nó.
- **Bộ giải level** tìm kiếm theo chiều sâu với quyết định mỗi 6 tick. Nó chứng minh level *có* đường thắng, không đánh giá độ khó. Độ khó cần playtest.
- Số [T] (hitbox hazard, lực pad/orb, gia tốc ship…) vẫn là giá trị khởi điểm của GDD và chưa được playtest để chỉnh.
- Editor trong game đã đủ mốc E0–E11 của `FDD_InGameLevelEditor.md` (mục 8.5, 8.6). Chưa đo hiệu năng ở 20.000 object và chưa thử cảm ứng trên thiết bị thật.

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

## 8. Bổ sung sau MVP

### 8.1 Slope (GDD 5.1)

`Slope` (1×1, 45°) và `SlopeWide` (2×1, ≈26.6°). Mặc định mặt dốc đi lên sang phải, khối nằm dưới; `flipX` đổi chiều dốc,
`flipY` lật thành dốc trần, xoay 180° = flipX + flipY (góc khác bị validator báo).

- Mặt dốc được xét tại **tâm** người chơi (tương đương hitbox dốc nhỏ của GDD 3.1).
- Khi bám dốc, vận tốc dọc = độ dốc × tốc độ ngang. Rời đỉnh dốc đi lên thì người chơi giữ vận tốc đó và bị bắn lên.
- Đi xuống dốc thì bám mặt dốc nếu tick trước đang đứng đất và không nhảy. Khi tâm đã vào dốc, dốc được ưu tiên hơn block mà tâm không còn đứng trên.
- Đâm vào cạnh đứng của dốc thì chết (hitbox solid chồng lên tam giác, kiểm tra bằng SAT).
- Ship, ball, UFO, swing trượt được trên dốc trần. Wave đi được trên dốc.

### 8.2 Trigger (GDD 5.5, tập con)

Trigger chạy khi icon chính đi qua x của nó, theo thứ tự x. Trigger có `spawnOnly=true` chỉ chạy khi một Spawn gọi.
Object gắn group bằng `groupIds`. Tham số đặt trong `params` (Level Editor: công cụ **Chọn**).

| Trigger | Tham số | Tác động |
|---|---|---|
| Move | `target, dx, dy, duration, easing=linear\|inOut` | Dời group. **Có va chạm**: object trong group bị Move là object động |
| Toggle | `target, on` | Ẩn/hiện group. **Có va chạm**. Object có `hidden=true` bắt đầu ẩn |
| Spawn | `target, delay` | Sau `delay` giây, chạy mọi trigger trong group đích |
| Color | `channel=bg\|ground, color, duration` | Đổi màu nền hoặc sàn (chỉ hình ảnh) |
| Alpha | `target, opacity, duration` | Độ trong suốt của group (chỉ hình ảnh) |
| Pulse | `channel, color, fadeIn, hold, fadeOut` | Nhịp sáng màu nền hoặc sàn (chỉ hình ảnh) |
| Camera | `zoom, offsetY, duration` | Zoom (nhân độ rộng khung nhìn) và lệch dọc camera (chỉ hình ảnh) |

- Move, Toggle, Spawn là trạng thái mô phỏng: độ dời, cờ ẩn và các tác vụ đang chạy nằm trong snapshot, nên checkpoint và bộ giải level vẫn tất định.
- Object bị Move nằm ngoài lưới không gian tĩnh và được duyệt riêng. Mỗi tick vẫn 0 byte cấp phát.
- Bốn trigger hình ảnh đi qua sự kiện `Script`. Khi hồi sinh tại checkpoint, `TriggerEffects.CatchUp` áp lại ngay trạng thái cuối của các trigger đã đi qua.
- "Test từ đây" bỏ qua các trigger nằm trước điểm bắt đầu.
- Level 2 dùng cổng mở bằng Move. Test `Level2_Gate_Needs_Move_Trigger` chứng minh replay sẽ chết ở cổng nếu bỏ trigger.

### 8.3 Input theo timestamp

`InputReader` dùng một `InputAction` gồm Space, W, ↑, chuột trái và chạm. Mỗi cạnh bấm/thả mang timestamp của Input System.
`InputTimeline` (Core) gán cạnh vào tick đầu tiên kết thúc sau thời điểm đó:

- Cạnh rơi vào phần thời gian dư chưa đủ một tick được giữ lại cho frame sau.
- Độ chính xác là một tick (4.2 ms) thay vì một frame (16.7 ms ở 60 FPS).
- Hai lần chạm trong cùng một frame không còn bị gộp làm một.
- Bấm chuột hoặc chạm lên nút UI không tính là nhảy. `OnPress` raycast tại vị trí bấm (`GetComponentInParent<Selectable>`) thay vì hỏi `IsPointerOverGameObject`, vì hàm này trong callback của Input System trả về trạng thái frame trước.
- `GameApp.Awake` tạo `InputReader`; `GameAppInputTests` đi qua đúng đường này (phím, chuột, hồi sinh). `InputUiFilterTests` phủ việc lọc nút UI: nhớ gọi `InputSystem.Update()` sau mỗi `Press`/`Release` vì fixture chỉ xử lý sự kiện khi được gọi.

### 8.4 Đo cấp phát GC

`GC.GetAllocatedBytesForCurrentThread` luôn trả 0 trên Mono của Unity, nên không dùng được để đo trong Editor.
Test `AllocationTests` làm như sau:

1. Ghi Profiler trên 600 frame thật cho mỗi level.
2. Gom các mẫu `GC.Alloc` theo chuỗi gọi.
3. Chỉ tính những mẫu nằm dưới marker `DashClone.*` (`ProfilerMarker` trong `GameApp`).

Kết quả hiện tại: 0 B ở cả 3 level. Phần cấp phát còn lại thuộc test runner, tác vụ của Editor và package 2D Animation.
Profiler từng bắt được một lỗi thật: pool của `LevelView` phình ra giữa lượt chơi. Đã sửa bằng cách tạo sẵn renderer cho cửa sổ đông object nhất ngay khi nạp level.

### 8.5 Editor trong game (FDD E1–E3)

Mở từ **Level của tôi → Sửa** hoặc **+ Level mới**. `GameApp.OpenInGameEditor(id)` nạp level từ `UserLevelStore`, tắt `InputReader` (click đặt block không sinh lần nhảy), rồi giao `Tick`/`Render` cho `EditorController`. Thoát thì bật lại input và về màn Level của tôi.

| Thao tác | Phím / chuột |
|---|---|
| Đặt (kéo để vẽ liên tục, một bước hoàn tác) | Chuột trái, công cụ Đặt (phím 1) |
| Xóa | Chuột phải, Shift + chuột trái, hoặc công cụ Xóa (phím 2) |
| Chọn, kéo khung, Shift/Ctrl để cộng thêm, kéo để di chuyển | Công cụ Chọn (phím 3) |
| Di chuyển camera | Chuột giữa kéo, Space + kéo, phím mũi tên (Shift: nhanh) |
| Zoom quanh con trỏ | Lăn chuột (6–160 block) |
| Xoay 90° / lật X / lật Y | R / F / G (vùng chọn khi ở công cụ Chọn, nếu không thì cọ) |
| Đổi cọ / snap | Q, E hoặc [ ] / N (1, 0.5, 0.25) |
| Hoàn tác, làm lại, sao chép, cắt, dán, chọn hết, lưu | Ctrl+Z, Ctrl+Shift+Z hoặc Ctrl+Y, Ctrl+C, Ctrl+X, Ctrl+V (tại con trỏ), Ctrl+A, Ctrl+S |
| Về đầu / cuối level | Home / End |
| Hủy thao tác → bỏ chọn → thoát (hỏi Lưu / Bỏ / Hủy nếu chưa lưu) | Esc |

Quyết định:

- Mọi quy tắc nằm trong `Core` (`EditorToolController`, `EditorViewport`) và có test dotnet (`EditorToolTests`). Lớp Game chỉ đổi input Unity sang tọa độ thế giới và vẽ.
- Vẽ nhanh không bỏ ô: giữa hai frame, nét vẽ được lấy mẫu dọc đoạn đường con trỏ đi qua.
- Chỉ đặt trong `0 ≤ x ≤ 5000` (FDD 8). Ngoài khoảng đó thì bỏ qua, không kẹp về mép.
- Dốc không nhận góc lạ: xoay 90° = lật X, 180° = lật X + Y, 270° = lật Y (khớp `LevelBaker.SlopeOf`).
- Xoay nhóm: vị trí xoay quanh tâm ô gần tâm khung chọn, nên nhóm đang nằm trên tâm ô vẫn nằm trên tâm ô. Thay đổi này áp dụng cho cả cửa sổ Unity Editor (dùng chung model).
- Đọc chuột/phím theo frame. Click trúng UI được xác định bằng raycast tại vị trí click (chỉ tính phần tử của EditorUI), không dùng `IsPointerOverGameObject`.
- Level được bake lại mỗi khi `Revision` đổi (kể cả khi đổi vùng chọn). Đủ nhanh với level cỡ level 4. Cần đo lại ở 20.000 object (A3) trước E4.

Chưa làm ở E3: palette có hình, inspector, group, lớp phủ đầy đủ (E4); chơi thử (E5); tự lưu (E6); chọn xoay vòng giữa các object chồng nhau (FDD 4.3); cảm ứng (E8).

### 8.6 Editor trong game (FDD E4–E11)

Toàn bộ lộ trình của `FDD_InGameLevelEditor.md` đã có code. Logic nằm trong `Core` và có test dotnet (`EditorPanelTests`, `PackageTests`, `PlaytestCoreTests`, `UserLevelStoreTests`); luồng Unity có test PlayMode `EditorFlowTests`.

| Mốc | Có gì | Nằm ở |
|---|---|---|
| E4 | Palette có sprite thật + ô tìm kiếm không dấu; inspector có kiểu theo `ParamSchema` (số, bật/tắt, lựa chọn, màu có ô mẫu, group đích + cảnh báo group rỗng); Bảng Chỉnh (nhích 0.25/0.5/1/5, ±45°/±90°, nhập góc, lật, scale 0.25–4); nhân đôi, lấy mẫu cọ, chọn cùng loại / bên trái / bên phải; dán đổi group sang ID trống nhỏ nhất; nét đứt trigger → group, viền màu theo group, hitbox, ẩn khối D/J/S/H/F hoặc trigger; lưới trên/dưới object, nền đen; 10 vị trí camera, thanh trượt dọc level, nút zoom; bảng phím (F1); danh sách lỗi hai mức (bấm để nhảy tới object); lớp chỉnh sửa | `LevelEditModel`, `EditorToolController`, `EditorQueries`, `LevelValidator.Check`; `EditorUI`, `EditorInspector`, `EditorPaletteView`, `EditorCanvasView` |
| E5 | Chơi thử từ đầu / điểm xuất phát / camera ("Thử từ đây"); bất tử, phát nhạc, hiện điểm bấm, ẩn HUD; Esc hoặc nút "Về editor" quay lại đúng camera và vùng chọn; đường đi + cờ điểm chết của lượt trước; "Lưu và chơi" | `EditorController.Playtest`, `GameApp.StartPlaytest/ReturnToEditor`, `StartState.At`, `GameSimulation.IgnoreDamage`, `PlaytestTrace` |
| E6 | Xác minh: thắng từ đầu (không practice, không bất tử) → replay + SHA-256 nội dung mô phỏng; đổi tên, nhạc, BPM, điểm xuất phát, lớp không mất huy hiệu; giới hạn level người dùng; JSON chặn số vô hạn, lồng quá sâu, chuỗi quá dài; phát hiện vòng Spawn; tự lưu mỗi 30 s và hỏi khôi phục | `LevelHash`, `LevelVerifier`, `UserLevelStore.SaveVerification`, `MiniJson`, `LevelValidator` |
| E7 | Bộ giải chạy tối đa 4 ms mỗi frame, hiện %, có Hủy; tìm thấy thì cho "Xem lời giải" | `LevelSolver.Begin/Step/Cancel` |
| E8 | Hai ngón kéo + chụm zoom; một ngón kéo camera, chạm nhẹ là bấm; công tắc Swipe (một ngón vẽ); màn hẹp hoặc dọc thì palette/inspector đóng thành ngăn kéo; vùng an toàn | `EditorInput.Touch`, `EditorUI.SetPanels` |
| E9 | Chèn nhạc ogg/mp3/wav: kiểm tra kích thước, magic bytes, giải mã thử, ≤ 6 phút; file chờ `{guid}.music-{băm}.{đuôi}` tới khi lưu nên Undo gỡ được; nghe thử, lệch nhạc ±0.01 s, gõ nhịp ra BPM; phát theo camera (Ctrl+Enter) và gõ vạch nhịp (B), snap vào vạch; nhạc người chơi được nạp trước khi vào level, hỏng thì dùng nhạc tự sinh | `AudioSniffer`, `TapTempo`, `LevelTimeline`, `UserMusicLoader`, `UserLevelStore.StageMusic/ResolveMusic` |
| E10 | Xuất zip (`manifest.json`, `level.json`, `music.*` kiểu Stored, `replay.json`), đọc lại kiểm tra rồi mới báo xong; nhập: whitelist tên, từ chối đường dẫn lạ, đếm byte thực (chống zip bomb), băm level và nhạc phải khớp, chạy lại replay để cấp xác minh, xem trước, trùng Id gốc thì "đã có" hoặc Thay thế / Giữ cả hai | `LevelPackage`, `GameApp.ExportUserLevel/ImportPackage`, `UserLevelStore.Import` |
| E11 | Dạng sóng (đỉnh mỗi 10 ms) dọc trục x theo tốc độ từng đoạn; hộp thoại chọn file gốc của Windows (comdlg32, không thêm plugin), nơi khác dùng trình duyệt trong game ở `Imports`/`Exports`; mẫu level Trống / Ship / Wave | `UserMusicLoader.Peaks`, `FilePicker`, `LevelTemplates` |

Quyết định cho các câu hỏi ở FDD mục 13 (theo đề xuất của FDD):

- Giữ cửa sổ Unity Editor, dùng chung `LevelEditModel` (dán trong cửa sổ đó giờ cũng đổi group sang ID trống).
- Giới hạn cả chiều dài (5.000 block) lẫn số object (20.000). Xác minh không bắt buộc để xuất; gói ghi rõ có hay không.
- Hỗ trợ ogg, mp3, wav; mp3 không giải mã được thì báo và gợi ý đổi sang ogg/wav. Đuôi gói là `.zip`.
- Điểm xuất phát, vạch nhịp, vị trí camera lưu trong khối `"editor"` của JSON; lớp lưu ở `"layer"` của object. Tất cả bị loại khỏi băm xác minh. Chơi từ điểm xuất phát lấy form/tốc độ/trọng lực/cỡ từ các portal phía trước (`StartState.At`), không tính gương, đôi, orb.
- Giữ phím E3; phím mới: Ctrl+D, I, T/Shift+T (45°), Shift+R, M (bước nhích), Alt+mũi tên, Ctrl/Alt+0–9, Enter, Ctrl+Enter, B, F1.
- `System.IO.Compression` có trong runtime Mono của Unity 6 (đã chạy thử `ZipArchive` trong Editor) nên `LevelPackage` nằm trong Core.

Khác FDD / còn giới hạn:

- Nút "Level Editor" ở menu giờ mở màn Level của tôi; cửa sổ Unity Editor vẫn mở từ menu DashClone.
- Nhân đôi đặt bản sao ngay bên phải khung chọn (GD đặt chồng lên bản gốc) để không tạo object trùng vị trí.
- Chơi thử chạy trên bản level đã qua JSON (số làm tròn 4 chữ số như khi lưu) để replay thắng xác minh đúng bản sẽ lưu.
- Màn chọn level chưa có tab "Của tôi"; chơi và Practice level người dùng đặt ở màn Level của tôi.
- Hộp thoại xuất luôn kèm replay khi level đã xác minh (không có ô bỏ chọn).
- Đã đo 20.000 object phần Core (`ScaleTests`, dotnet, 2026-10-22): bake 16–19 ms (rải đều / dồn vào 200 block), mô phỏng ≤ 0,1 ms mỗi frame 4 tick, 0 byte cấp phát trong 1.200 tick. `PairTeleports` từng là O(n²) (373 ms với 20.000 portal vào không có portal ra), nay duyệt ngược còn 8 ms.
- Chưa đo: `LevelView`/`EditorCanvasView` ở 20.000 object trong Unity (số renderer, draw call, frame time), máy yếu với nhạc 6 phút, mp3 trên từng nền tảng, cảm ứng trên thiết bị thật.

### 8.7 Object trang trí và nhập trang trí từ Geometry Dash

- 10 loại trang trí `DecoSquare`…`DecoLine` (id 90–99, GDD 5.6): `ObjectCategory.None`, không vào lưới va chạm, không tính vào độ dài level, không bị cảnh báo trùng vị trí, không vẽ hitbox. Nhóm "Trang trí" trong palette; tham số `color`, `z`, `opacity`, `spin`, `hidden` (`ParamSchema`).
- `LevelView` giữ màu, thứ tự vẽ (`ObjectVisuals.DecoOrder`: B4..B1 = 0..3, T1 = 12, T2 = 32, T3 = 34) và tốc độ quay riêng cho từng object, tính một lần lúc `Bind`.
- `GdImporter` đổi trang trí GD qua `GdDecoTable` (737 ID, sinh từ tên texture trong OpenGD `object.json`: hình, lớp Z mặc định, kênh màu mặc định). Màu lấy từ kênh màu của header (kS38: RGB, độ mờ, màu người chơi, chép kênh), kênh 1005/1006 = màu player của game. Khối passable / gai no-touch thành khối/tam giác trang trí. Viền khối, phối cảnh, mây, cỏ, pixel art, lửa, hạt hiệu ứng vẫn bị bỏ (không đoán được hình).
- Tùy chọn bỏ trang trí: ô "Nhập cả trang trí" trong cửa sổ Import GD, `--no-deco` ở `Tools/GdImport`.
- Press Start (73.330 object GD): giữ 51.398 trang trí, tổng 62.596 object, JSON 7,5 MB; mô phỏng giống hệt khi bỏ trang trí. Chưa đo hiệu năng vẽ trong Unity với số object này.
