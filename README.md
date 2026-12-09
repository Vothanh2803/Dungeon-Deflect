# ⚔️ Dungeon Deflect

**Dungeon Deflect** là game đánh theo lượt kết hợp thẻ bài và phản xạ thời gian thực, phong cách 2D Pixel Art. Ở lượt của mình, bạn xếp thẻ bài thành một **Chain** để tấn công. Ở lượt của quái, bạn phải **Deflect** từng đòn đánh đúng nhịp, tích **Momentum**, phá thế thủ của địch và tung đòn **Counter** kết liễu.

---

![Platform](https://img.shields.io/badge/Platform-Android%20%7C%20Web-orange?style=for-the-badge)
![Engine](https://img.shields.io/badge/Engine-Unity%206-blue?style=for-the-badge&logo=unity)
[![Play on Itch.io](https://img.shields.io/badge/Ch%C6%A1i_tr%C3%AAn-Itch.io-fa5c5c?style=for-the-badge&logo=itchdotio&logoColor=white)](https://vpthanh.itch.io/dungedon-deflect)
[![Download for Android](https://img.shields.io/badge/Tải_về-Android-3DDC84?style=for-the-badge&logo=android&logoColor=white)](#)

<img width="892" height="586" alt="Screenshot 2026-12-09 203725" src="https://github.com/user-attachments/assets/3318554b-10cd-48b8-8ff2-191a35471350" />


---

## 🔁 Core gameplay loop

```
Lượt người chơi  →  Lượt quái  →  Lượt người chơi  → ...
 (xếp Chain,         (Deflect đòn đánh
  Compile, EXECUTE)    theo thời gian thực)
```

- **Lượt người chơi:** rút bài, kéo thẻ vào Chain, Compile các thẻ cùng loại rồi bấm **EXECUTE** để nhân vật tung toàn bộ chuỗi đòn.
- **Lượt quái:** quái tiến lên và tung combo gồm các đòn **Light** và **Heavy**. Bạn phản đòn bằng một nút duy nhất: **Deflect**.
- Biểu tượng **ý định (Intent)** trên đầu quái báo trước đòn sắp tới và lượng sát thương, để bạn tính Chain cho phù hợp.
  <img width="2547" height="1141" alt="Screenshot 2026-12-09 205205" src="https://github.com/user-attachments/assets/15912380-eca1-4232-8597-c2d68593c5e7" />


---

## 🃏 Hệ thống thẻ bài

Mỗi lượt bạn có một bộ bài trên tay (khởi đầu 4 lá) và một **Chain gồm 5 ô**. Thẻ được kéo vào Chain theo thứ tự; khi EXECUTE, chuỗi chạy từ trái sang phải.

| Loại | Màu khung | Vai trò | Ví dụ |
|---|---|---|---|
| ⚔️ **Attack** | Đỏ | Gây sát thương, tăng Posture của địch | Quick Slash, Twin Slash, Heavy Cleave |
| 🛡️ **Defense** | Xanh | Tạo Shield, tăng hiệu quả Deflect ở lượt quái kế tiếp | Bulwark, Riposte, Calm Mind |
| ✨ **Buff** | Tím | Hồi máu, tăng sát thương cho cả Chain, rút thêm bài... | Whetstone, Fury, Second Wind, Loop |

- **Ô Chain có giá:** 3 ô đầu miễn phí, ô thứ 4 và thứ 5 tốn Momentum, nên Chain dài phải "kiếm" được.
- **Buff đặt trước, Attack đặt sau:** Buff như *Whetstone* (+20% sát thương) chỉ ảnh hưởng các thẻ Attack đứng sau nó trong Chain.
- **Discard:** kéo thẻ không cần vào ô Discard để đổi lấy +1 Momentum.

<img width="1792" height="764" alt="cards_spritesheet" src="https://github.com/user-attachments/assets/2216f846-334b-4eef-9f22-6264a39dcd05" />

---

## 🔗 Compile: ghép thẻ

Các thẻ **cùng loại** (Attack với Attack, Defense với Defense) đứng cạnh nhau trong Chain có thể được **Compile** bằng Momentum để hợp thành **một thẻ mạnh hơn**. Ghép càng nhiều thẻ, thẻ tạo ra càng mạnh.

Compile là cách biến Momentum kiếm được ở lượt quái thành sức mạnh ở lượt của mình.

---

## 🛡️ Deflect: phản đòn theo nhịp

Toàn bộ lượt quái xoay quanh **một nút duy nhất** (`F` trên bàn phím, nút Deflect trên màn hình cảm ứng):

| Thao tác | Dùng cho | Thời điểm | Phần thưởng |
|---|---|---|---|
| **Tap Deflect** | Đòn **Light** | Bấm ngay lúc đòn sắp chạm (cửa sổ ~0.35 s) | +1 Momentum, +Posture địch |
| **Charge Deflect** | Đòn **Heavy** (và cả Light) | **Giữ** nút cho tới khi tích đầy, **thả** đúng lúc đòn chạm | +2 (Light) / +3 (Heavy) Momentum, +Posture lớn |

- **Đòn Heavy không thể Tap:** biểu tượng giọt máu nhấp nháy theo nhịp báo hiệu Heavy sắp tới, và phải Charge Deflect mới chặn được.
- **Chống spam:** bấm liên tục làm cửa sổ Tap co lại, nên chỉ bấm đúng nhịp mới hiệu quả.
- **PERFECT!:** chặn sạch cả combo được thưởng thêm +3 Momentum.
- **Adaptive Assist:** cửa sổ Deflect tự nới hoặc siết nhẹ theo phong độ của người chơi.


---

## 💥 Posture và Counter

Mỗi kẻ địch có thanh **Posture** (thế thủ). Thanh này đầy dần khi bạn Deflect và khi đòn Attack của bạn trúng, và tụt khi bạn bị đánh trúng.

1. **Posture đầy**, kẻ địch đã sơ hở.
2. **Charge Deflect một đòn Heavy** để phá thế (BREAK).
3. **Counter QTE:** một vòng tròn thu nhỏ dần. **Chạm đúng lúc vòng tròn khớp với vòng trong.**
4. Trúng: nhân vật lao tới tung đòn Counter (25 + 20% máu tối đa của địch), kèm slow-motion, rung camera và +5 Momentum, đồng thời cắt ngang combo của quái.

Vòng lặp **Deflect → Posture → Counter → Momentum → Compile** là xương sống của trò chơi: chơi phòng thủ càng giỏi thì lượt tấn công càng mạnh.

---

## 🗺️ Nội dung

- **2 màn Training** có hướng dẫn theo dạng nhiệm vụ (Task), dạy dần Deflect, Compile, Charge Deflect, Posture và Counter.
- **Các màn chính** (The Village, The Castle...), mỗi màn gồm nhiều trận với kẻ địch và combo riêng.
  <img width="1554" height="704" alt="Screenshot 2026-12-09 205047" src="https://github.com/user-attachments/assets/9ccd853d-8766-454b-86ba-ee7d38d4f3c0" />


---

## 🕹️ Điều khiển

| Hành động | Android / Web (cảm ứng) | Bàn phím |
|---|---|---|
| Kéo thẻ vào Chain / Discard | Kéo thả | Chuột |
| Compile / EXECUTE | Chạm nút | Click |
| Deflect (Tap) | Chạm nút Deflect | `F` |
| Charge Deflect | Giữ rồi thả nút Deflect | Giữ / thả `F` |
| Counter | Chạm khi vòng khớp | `F` |

---

## 🛠️ Công nghệ sử dụng

- **Unity 6 (URP 2D):** C#, kiến trúc Component-based và ScriptableObjects (dữ liệu thẻ bài, combo của quái, màn chơi).
- **Unity Input System:** một hệ thống input chung cho bàn phím và cảm ứng.
- **DOTween:** toàn bộ hiệu ứng UI (thẻ bay, Momentum bay vào Chain, thanh máu, rung, nảy), cùng hitstop và slow-motion.
- **Nền tảng:** Android, Web (WebGL).

---

## 📥 Cài đặt

1. **Clone repository:**

```bash
git clone https://github.com/Vothanh2803/Project-D.git
```

2. Mở project bằng **Unity 6** (Unity Hub → Add → chọn thư mục project).
3. Mở scene `Assets/Scenes/MainMenu.unity` rồi bấm **Play**.
