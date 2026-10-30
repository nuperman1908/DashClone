# Kế hoạch: bổ sung object gameplay còn thiếu cho DashClone

## Context
Dự án (Unity, `Assets/_Project/Scripts`) đã có phần lớn object gameplay: khối, slope, spike, saw, 8 portal form, portal trọng lực/size/mirror/dual/teleport/tốc độ/reverse, 5 pad, 10 orb, block D/J/S/H/F, coin, item pickup, 25 trigger. Danh sách tham chiếu là `GeometryDash_2.2_Objects.md`. Mục tiêu: thêm những object gameplay còn thiếu so với danh sách đó. Object cùng công dụng và cùng hình dạng chỉ lấy 1 (các biến thể sprite/ID khác nhau được import về cùng một type, như spike và saw đang làm).

Quy ước hiện có (đã khảo sát): thêm enum vào `ObjectType.cs` (không đổi số cũ), khai báo ở `ObjectRegistry.cs`, thêm `IInteractable` nếu là orb/pad/portal, thêm `ParamSchema`, `LevelBaker`/`BakedObject`, `EditorPalette`, `ObjectVisuals`, mapping trong `GdImporter`, và test EditMode. Bảng handler và visual giới hạn ID < 256.

## Phạm vi: những gì thực sự thiếu
**Object mới (type mới)**
| Nhóm | Type mới | GD ID |
|---|---|---|
| Orb | OrbTeleport (dịch chuyển tới object trong nhóm đích) | 3027 |
| Khối | BreakableBlock (vỡ khi va, hiện chỉ import thành Block thường) | 143 |
| Khối | ForceBlock (vuông), ForceCircle (tròn): tác dụng lực lên player | 2069, 3645 |
| Khối | ToggleBlock (player chạm thì bật/tắt group), CollisionStateBlock | 3643, 3640 |
| Trigger | PlayerControl, Gravity, TimeWarp, FollowPlayerY | 1932, 2066, 1935, 1814 |
| Trigger | Keyframe, AreaMove, AreaRotate, AdvancedFollow | 3033, 3006, 3007, 3016 |
| Trigger | TriggerPickup, ItemEdit, ItemCompare, ItemPersistent, Reset | 1817, 3619, 3620, 3641, 3618 |
| Trigger | Time, TimeEvent, TimeControl, Sequence, AdvancedRandom | 3614, 3615, 3617, 3607, 2068 |

**Không tạo type mới, chỉ thêm tham số vào type có sẵn**
- Instant Count (1811) là tham số `instant` của TriggerCount; Instant Collision (3609) là tham số `instant` của TriggerCollision.
- Pause/Resume là tham số `mode` của TriggerStop (1616).
- Pickup key/heart/potion/skull/clock (1275, 1587, 1589, 1598, 3601 và ổ khóa 1276/1588/1590/1599) cùng công dụng với ItemPickup: import về ItemPickup với tham số `item` khác nhau.
- Các biến thể spike, saw, wavy, waffle, half block đã import được về Spike/Saw/Block: giữ nguyên.

**Sửa mapping import đang sai hoặc thiếu**
- Block D/J/S/H/F: thêm GD ID 1755, 1813, 1829, 1859, 2866 vào `GdImporter` (hiện rơi vào unknown).
- Coin: hiện Coin ← 1329 và CoinUser ← 142; theo bảng tham chiếu 1329 là user coin, 142 là secret coin. Cần xác nhận rồi đổi chiều.
- Teleport portal 2064 (cam) và 2902 (xanh) chưa import; chỉ có 747.
- GD 3610 đang nằm trong danh sách `Unsupported` ("Edit Area") và xung đột với Damage Square: gỡ khỏi `Unsupported` khi thêm DamageBlock.
- Gỡ khỏi `Unsupported` mọi ID của trigger vừa được hỗ trợ (1932, 1935, 1814, 1811, 3609, 1817, 2068).

**Cố ý bỏ ra ngoài (không ảnh hưởng gameplay hoặc yêu cầu bỏ)**: fading platform, trigger Gameplay, jetpack (là ship portal ở chế độ platformer), trigger thuần hình ảnh (shader, background, song/SFX), đĩa mềm 4539 (chỉ là collectible).

## Phân bổ ID enum (không đụng số cũ)
- Object mới: dải trống 140–159, nhóm theo thứ tự: OrbTeleport 140, BreakableBlock 141, ForceBlock 142, ForceCircle 143, DamageBlock 144, DamageCircle 145, ToggleBlock 146, CollisionStateBlock 147. `IsOrb` hiện là 50–59 đã đầy nên sửa thành kiểm tra tường minh gồm OrbTeleport.
- Trigger mới: 218–235 theo bảng trên (còn dư tới 249 cho `IsScriptTrigger`).

## Các giai đoạn thực hiện (mỗi giai đoạn tự chạy được test)
1. **Mapping import (rủi ro thấp)**: D/J/S/H/F, coin, teleport 2064/2902, pickup key/heart/…, gỡ khỏi `Unsupported`. Test: mở rộng `GdImporterTests`.
2. **Khối mới**: BreakableBlock, DamageBlock/Circle, ForceBlock/Circle, ToggleBlock, CollisionStateBlock. Va chạm xử lý trong `GameSimulation` (khu vực `CheckHazards` ~1239 và va chạm khối ~1028–1065); ForceBlock cần thêm trạng thái lực vào `PlayerState`. Test: `CollisionTests`, test mới cho force/damage/breakable.
3. **OrbTeleport**: viết `IInteractable` trong `Interactables.cs`, đăng ký ở `ObjectRegistry.BuildHandlers`, dùng lại cơ chế group đích của `TeleportPortal`. Test: mở rộng `SpiderOrbTests`/`InteractionTests`.
4. **Trigger điều khiển player**: PlayerControl, Gravity, TimeWarp, FollowPlayerY, kèm tham số instant/pause/resume. Mỗi trigger thêm một `case` trong `GameSimulation.Fire` (~443–513). Test: `GdTriggerParityTests`, `TriggerTests`.
5. **Hệ item**: TriggerPickup, ItemEdit, ItemCompare, ItemPersistent, Reset; dùng bộ đếm item sẵn có của TriggerCount/ItemPickup. Test: `CountRandomTests`.
6. **Logic thời gian và ngẫu nhiên**: Time, TimeEvent, TimeControl, Sequence, AdvancedRandom. Cần bộ đếm thời gian tất định trong simulation (không dùng deltaTime thật). Test: `TriggerLogicTests`, `DeterminismTests`.
7. **Chuyển động nâng cao**: Keyframe, AreaMove, AreaRotate, AdvancedFollow. Hệ chuyển động hiện nằm ở `IsMotionTrigger` (`BakedLevel.cs:214`) và `TriggerEffects`. Đây là phần rủi ro cao nhất, làm cuối.

Mỗi type mới đi qua cùng một chuỗi: `ObjectType.cs` → `ObjectRegistry.CategoryOf`/`HitboxOf` → `ParamSchema.ForCore` + `HelpCore` → `LevelBaker`/`BakedObject` → `EditorPalette` (Groups + DisplayName) → `ObjectVisuals` (`Zone(...)` cho trigger/khối ẩn) → `GdImporter.TryTrigger`/`Direct`.

## File chính sẽ sửa
`Core/Level/ObjectType.cs`, `Core/Level/ObjectRegistry.cs`, `Core/Interaction/Interactables.cs`, `Core/Level/LevelBaker.cs`, `Core/Level/BakedLevel.cs`, `Core/Editing/ParamSchema.cs`, `Core/Editing/EditorPalette.cs`, `Core/Import/GdImporter.cs`, `Core/Simulation/GameSimulation.cs`, `Core/Simulation/PlayerState.cs`, `Game/Views/ObjectVisuals.cs`, `Game/Views/TriggerEffects.cs`, cùng test trong `Assets/Tests/EditMode`. Ghi lại thay đổi vào `DOC/FDD_GDObjectEditor.md` (mục changelog).

## Kiểm chứng
- Chạy EditMode qua menu DashClone → Run Tests → EditMode (kết quả ở `Temp/dashclone_test_results.txt`); cần xanh toàn bộ, đặc biệt `FoundationTests` (enum không đổi số), `PaletteTabsTests` (mỗi type đúng một nhóm) và `DeterminismTests`.
- Test mới cho từng type (hành vi, schema, import).
- Mở một level mẫu trong editor, đặt từng object mới, chạy playtest và kiểm tra bằng Unity MCP (`Unity_GetConsoleLogs`, chụp scene).
- Nhập lại level GD "Object IDs New 2.gdlvl" bằng importer và kiểm tra số object bị rơi vào unknown giảm.
