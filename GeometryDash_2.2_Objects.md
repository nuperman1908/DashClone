# Object ảnh hưởng gameplay trong Geometry Dash 2.2

> Ghi chú độ tin cậy: ID lấy từ bảng ID của thư viện `gdlib`, bảng "Common Object IDs" của một công cụ cộng đồng và trang [GD Info Explorer – Object IDs](https://flowvix.github.io/gd-info-explorer/ids) (nguồn đầy đủ nhất, cập nhật 2.2). Hiệu ứng lấy từ wiki cộng đồng (geometrydash.wiki.gg). Mục nào ghi **"chưa có ID"** hoặc **"chưa xác định"** nghĩa là các nguồn tôi truy cập được không nêu ID rõ ràng, tôi không đoán. Bảng ghép tên-ID ở trang GD Info Explorer do công cụ trích tự động. Đã đối chiếu với level "Object IDs New" (bản 2.2, 4074 ID từ 1 đến 4539): mọi ID trong file này đều tồn tại trong level, trừ 142 (secret coin, object ẩn). Level chỉ ghi số ID, không có tên, nên việc ghép tên với ID vẫn dựa vào các nguồn ở cuối file. Wiki không cho giá trị jump rõ theo từng gamemode nên file này không ghi số jump cho orb/pad.

Tổng quan: object ID tăng dần từ **1** đến **4539** (đĩa mềm 2.2).

---

## 1. Hazard (gây chết khi chạm)

| Object | ID | Ghi chú |
|---|---|---|
| Spike | 8 | Chạm là chết |
| Ground spikes | 9 | |
| Small spike | 39 | |
| Transparent spikes (huge/big/medium/small) | 18 / 19 / 20 / 21 | Biến thể mờ |
| Ground spikes wavy | 61 | |
| Buzzsaw big / medium / small | 88 / 89 / 98 | Lưỡi cưa |

- Hitbox quái và lưỡi cưa giữ nguyên dù hình ảnh có animation.
- Hazard mờ dần (từ 1.6) mờ đi khi icon lại gần; chết thì mọi hazard ẩn trên màn hình lộ ra.
- Spike có viền đen là **giả**, không gây hại, chỉ để trang trí.
- Hazard tô màu được từ 1.7; hazard black preset tô màu được từ 2.1.

## 2. Block và nền tảng đặc biệt

| Object | ID | Hiệu ứng |
|---|---|---|
| Block mặc định | 1 | Nền tảng cơ bản |
| Half block | 40 | |
| Wavy block floor | 62 | |
| Waffle block | 83 | |
| Slope (dốc) | 289 (và các ID dốc khác) | Icon đi theo góc nghiêng, tốc độ ngang không đổi (từ 1.8) |
| Destructible block (Breakable Brick) | 143 | Vỡ khi va ngang (đôi khi va dọc), không làm icon chết (từ 1.6) |
| Collision block | 1816 | Dùng với Collision trigger |
| Collision state block | 3640 | |
| Toggle block | 3643 | |

### Block chức năng

Nguồn ID gọi các block này là "modifier" (chỉ ghép tên theo hiệu ứng, không có nhãn D/J/S/H/F trong nguồn nên phần ghép chữ cái là suy luận):

| Block (theo wiki) | ID (theo nguồn ID) | Từ | Hiệu ứng |
|---|---|---|---|
| D (Dart) ≈ Allow Wave Drag Modifier | 1755 | 2.1 | Wave không bị chết khi chạm nền tảng |
| J (Jump) ≈ Stop Jump Buffer Modifier | 1813 | 2.1 | Cube không nhảy lại khi giữ input sau orb |
| S (Stop) ≈ Stop Dash Modifier | 1829 | 2.1 | Hủy hiệu ứng dash orb |
| H (Hit/Head) ≈ Allow Head Collision Modifier | 1859 | 2.1 | Chặn sát thương phía trên với cube, robot, spider |
| F (Flip) ≈ Gravity Flip Modifier | 2866 | 2.2 | Đảo trọng lực khi icon đập vào từ bên dưới |
| Force Block | 2069 | 2.2 | Tác dụng lực lên player; các block cùng Force ID không cộng dồn |
| Force Circle | 3645 | 2.2 | Phiên bản tròn của Force Block |
| Damage Square / Damage Circle | 3610 / 3611 | 2.2 | Block gây sát thương |
| Player Touch Toggle Block | 3643 | 2.2 | Bật/tắt khi player chạm |

## 3. Portal

### Portal hình dạng (gamemode)

| Portal | ID | Đặc điểm |
|---|---|---|
| Cube | 12 | Nhảy ngắn, rơi dốc; không có trần giới hạn (grid 80+) |
| Ship | 13 | Giữ để bay lên, thả để hạ dần; grid 10 |
| Ball | 47 | Đảo trọng lực khi chạm bề mặt; grid 8 |
| UFO | 111 | Mỗi lần bấm nhảy một nhịp nhỏ, rơi dần; grid 10 |
| Wave | 660 | Đi chéo tốc độ không đổi: độ dốc ±1 (45°); mini ±2 (~63,435°); grid 10 |
| Robot | 745 | Nhảy theo thời gian giữ, không có trần (grid 80+) |
| Spider | 1331 | Dịch chuyển tức thời tới bề mặt gần nhất phía trên/dưới và đảo trọng lực; grid 9 |
| Swing (2.2) | 1933 | Đảo trọng lực mỗi lần bấm, chuyển động dần; grid 10 |

Jetpack không phải portal riêng: đó là ship portal (13) ở chế độ platformer.

Ship, Ball, UFO, Swing đều có biến thể mini (bay lên/hạ nhanh hơn).

### Portal thao tác (manipulation)

| Portal | ID | Hiệu ứng |
|---|---|---|
| Gravity thường | 10 | Tắt trọng lực đảo |
| Gravity đảo | 11 | Bật trọng lực đảo |
| Gravity C (2.2, màu xanh lá) | 2926 | Chuyển đổi trọng lực (toggle) |
| Mirror (đảo chiều màn hình) | 45 (reverse) / 46 (normal) | Đảo hướng chạy |
| Size thường | 99 | Icon cỡ thường |
| Size nhỏ (mini) | 101 | Icon cỡ mini |
| Dual (hai icon) | 286 (bật đôi) / 287 (về đơn) | Icon thứ hai có màu và trọng lực ngược |
| Teleportation | 747 (cặp liên kết) / 2064 (cam, không liên kết) / 2902 (xanh, không liên kết) | Dịch chuyển giữa các cổng theo trục y (nâng cao: cả trục x) |

### Portal tốc độ

| Tốc độ | ID | Hệ số | Grid unit/giây |
|---|---|---|---|
| Chậm | 200 | ~0,852× | 8,372 |
| Thường | 201 | 1,0× | 10,386 |
| Nhanh | 202 | ~1,257× | 12,914 |
| Rất nhanh | 203 | ~1,517× | 15,6 |
| Cực nhanh | 1334 (nguồn gọi "Red Fast Speed Portal"; ghép với mức 1,856× là suy luận) | ~1,856× | 19,2 |

Dual: lưới bị khóa 9 đơn vị, hoặc 10 nếu một icon là ship, UFO, swing hoặc wave.

## 4. Orb (trước 2.2 gọi là "ring")

| Orb | ID | Hiệu ứng | Từ |
|---|---|---|---|
| Yellow | 36 | Nhảy cao vừa | 1.3 |
| Blue (cyan gravity) | 84 | Đảo trọng lực | 1.3 |
| Pink | 141 | Nhảy thấp | 1.5 |
| Red | 1333 | Nhảy cao | 2.1 |
| Green (gravity) | 1022 | Đảo trọng lực và bật lên; độ cao tùy vận tốc lúc chạm, trung bình thấp hơn yellow một chút | 2.0 |
| Black (drop) | 1330 | Ném icon xuống | 2.1 |
| Green dash | 1704 | Giữ icon chuyển động thẳng | 2.1 |
| Magenta dash (Pink Gravity Dash) | 1751 | Chuyển động thẳng và đảo trọng lực khi chạm | 2.1 |
| Custom (toggle) | 1594 | Kích hoạt trigger khi chạm; tô màu tùy ý | 2.1 |
| Spider orb | 3004 | Dịch chuyển tới bề mặt gần nhất như dạng Spider | 2.2 |
| Teleport orb | 3027 | Dịch chuyển tới object trong nhóm đích, chọn ngẫu nhiên nếu có nhiều | 2.2 |

## 5. Pad

| Pad | ID | Hiệu ứng | Từ |
|---|---|---|---|
| Yellow | 35 | Nhảy cao vừa | 1.2 |
| Blue (cyan gravity) | 67 | Đảo trọng lực | 1.3 |
| Pink | 140 | Nhảy thấp | 1.5 |
| Red | 1332 | Nhảy cao | 2.1 |
| Teleportation pad (Spider Pad) | 3005 | Dịch chuyển tới bề mặt gần nhất như dạng Spider | 2.2 |

## 6. Collectible và vật nhặt

| Object | ID | Ghi chú |
|---|---|---|
| User coin | 1329 | |
| Secret coin | 142 (hiện ở diện ẩn) | |
| Đĩa mềm (2.2) | 4539 | |
| Pickup: Key / Heart / Potion (flask) / Skull / Clock | 1275 / 1587 / 1589 / 1598 / 3601 (ổ khóa tương ứng: 1276 / 1588 / 1590 / 1599) | Vật nhặt báo hiệu có trigger; dùng với Pickup/Item trigger |

## 7. Trigger ảnh hưởng gameplay

Chỉ trigger làm thay đổi gameplay, không tính trigger thuần hình ảnh (color, alpha, pulse, shake, trail, background, particle…).

### Chuyển động và vị trí object

| Trigger | ID | Từ | Hiệu ứng |
|---|---|---|---|
| Move | 901 | 2.0 | Di chuyển nhóm object, đổi vị trí hazard/nền tảng |
| Rotate | 1346 | 2.1 | Xoay nhóm quanh tâm |
| Follow / Advanced Follow / Follow Player Y | 1347 / 3016 / 1814 | 2.1 | Nhóm object di chuyển theo nhóm khác hoặc theo Y của player |
| Keyframe | 3033 | 2.2 | Di chuyển nhóm theo hoạt ảnh keyframe |
| Area Move / Area Rotate | 3006 / 3007 | 2.2 | Di chuyển/xoay object trong một vùng quanh mục tiêu |
| Toggle | 1049 | 2.0 | Bật/tắt nhóm object (hazard, nền tảng xuất hiện/biến mất) |

### Điều khiển player và vật lý

| Trigger | ID | Từ | Hiệu ứng |
|---|---|---|---|
| Player Control | 1932 | 2.2 | Dừng nhảy, di chuyển, xoay hoặc trượt của player |
| Reverse | 1917 | 2.2 | Đảo hướng chạy hiện tại |
| Gravity Force | 2066 (đã xác nhận trong editor: trigger tên "Gravity", biểu tượng mũi tên xuống; ghép với "Gravity Force" của wiki là suy luận) | 2.2 | Đổi độ cao nhảy và tốc độ rơi (trừ wave) |
| TimeWarp | 1935 | 2.2 | Tăng/giảm tốc độ game |
| Gravity trigger | 2066 | 2.2 | Trigger trọng lực (tên theo bảng gdlib) |
| Camera zoom | 1913 | | Zoom camera (ảnh hưởng tầm nhìn) |

### Sự kiện, đếm và điều kiện

| Trigger | ID | Từ | Hiệu ứng |
|---|---|---|---|
| Touch | 1595 | 2.1 | Chạm/giữ để bật/tắt nhóm |
| On Death | 1812 | 2.1 | Kích hoạt khi player chết |
| Collision / Instant Collision | 1815 / 3609 | 2.1 | Kích hoạt khi hai collision block chạm nhau |
| Count / Instant Count | 1611 / 1811 | 2.1 | Kích hoạt khi đủ số lượng item |
| Pickup, Item Compare, Item Edit, Item Persistent | 3620 (Compare), 3619 (Edit), 3641 (Persistent), 1817 (Pickup) | 2.1–2.2 | Theo dõi, so sánh, chỉnh bộ đếm item |
| Time, Time Event, Time Control | 3615 (Time event), 3617 (Time control) | 2.2 | Bộ đếm giờ, kích hoạt theo thời gian, tạm dừng/tiếp tục |
| Stop (kèm Pause/Resume) | 1616 | 2.1; Pause/Resume 2.2 | Dừng, tạm dừng hoặc tiếp tục các trigger trong nhóm |
| Spawn | 1268 | 2.0 | Kích hoạt trigger theo nhóm |
| Sequence | 3607 | 2.2 | Chạy các nhóm theo thứ tự |
| Random | 1912 | 2.1 | Chọn ngẫu nhiên giữa hai nhóm |
| Advanced Random | 2068 | 2.2 | Chọn ngẫu nhiên nhiều nhóm có trọng số |
| Reset group | 3618 | 2.2 | Đặt lại nhóm |
| End | 3600 | 2.2 | Kết thúc level |

Khác: Counter (hiển thị bộ đếm) ID 1615, Song trigger ID 1934, Camera/Shake ID 1520 (Shake, chủ yếu hình ảnh).

---

## Nguồn

- [Geometry Dash Wiki – Portals](https://geometrydash.wiki.gg/wiki/Portals): portal, tốc độ, grid.
- [Geometry Dash Wiki – Transporters](https://geometrydash.wiki.gg/wiki/Transporters): pad và orb.
- [Geometry Dash Wiki – Triggers](https://geometrydash.wiki.gg/wiki/Triggers): trigger và block chức năng.
- [Geometry Dash Wiki – Objects](https://geometrydash.wiki.gg/wiki/Objects): hazard, block đặc biệt.
- [GD Info Explorer – Object IDs](https://flowvix.github.io/gd-info-explorer/ids): ID đầy đủ cho portal, orb, pad, block, trigger 2.2.
- [gdlib – bảng object ID](https://docs.rs/crate/gdlib/0.2.5/source/src/gdobj/mod.rs): ID portal, orb, pad, spike, saw, trigger.
- [GD Level Generator – Common Object IDs](https://entity12208.github.io/GD-Level-Generator/): ID bổ trợ (portal size, pad, orb, user coin).
- [GD Knowledge – Object IDs](https://a-zalt.github.io/gdknowledge/resources/object_ids.html): lịch sử ID, ID bị bỏ trống.
- [RobTop – GDEditor.pdf](https://www.robtopgames.com/files/GDEditor.pdf): tài liệu chính thức về editor (có thể cũ).
