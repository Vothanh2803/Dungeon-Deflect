PROJECT D — KNIGHT ADDITIONAL ANIMATIONS

Source: Knight 2D Pixel Art / Sprites / with_outline.
Pixel dimensions: each cell 96x84, one horizontal row, transparent RGBA.
Ground: lowest foot row61; rows62..83 empty. Existing source layout retained.
Palette: only the22 specified colors, binary alpha0/255.

PARRY_SUCCESS.png:5 frames,480x84. Suggested14FPS, no loop.
CHARGE_START.png:3 frames,288x84. Suggested12FPS, no loop.
CHARGE_HOLD.png:4 frames,384x84. Suggested8FPS, loop.
CHARGED_RELEASE.png:4 frames,384x84. Suggested15FPS, no loop.
CHARGED_RELEASE_SWORD.png:4 frames,384x84. Horizontal sword release alternative.
COUNTER_ATTACK.png:8 frames,768x84. Suggested15FPS, no loop.

Revision:shield-release frames2/3 use corrected shield separation and continuous
shoulder/elbow/wrist plate clusters. The sword-release alternative has the same
first and final frames, ground contact and cell layout as the shield release.

Pixel-identical handoff poses:
IDLE[0] = CHARGE_START[0] = PARRY_SUCCESS[4] = CHARGED_RELEASE[3]
        = COUNTER_ATTACK[0] = COUNTER_ATTACK[7].
CHARGE_START[2] = CHARGE_HOLD[0] = CHARGED_RELEASE[0].
CHARGED_RELEASE_SWORD[0] = CHARGED_RELEASE[0].
CHARGED_RELEASE_SWORD[3] = CHARGED_RELEASE[3].
CHARGE_HOLD[0] has no energy particles, allowing an exact entry pose.
All indexes are zero-based.

Unity:Sprite(2D and UI),Multiple,Grid By Cell Size96x84,Point filter,
no compression,no mipmaps. Keep the original asset pivot and PPU settings.
Source inspected uses center pivot(0.5,0.5),100PPU.
No Unity project files were modified. PNGs only; no Animator or clips installed.
Native source poses and small rigid pixel edits preserve the character design.
The preview is separate and includes the source IDLE/DEFEND for comparison.
