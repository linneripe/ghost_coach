# PingPang
Virtual reality ping pong aiming for maximum physics fidelity.

Uses Unity XR and targets standalone Meta Quest headsets.

https://github.com/user-attachments/assets/65bbd361-80c7-4f36-8441-1f453e02a7d6

## How to Use Ghost Coach

Ghost Coach is a table tennis training mode. A semi-transparent ghost coach, recorded with motion capture, shows a stroke over and over, and you practise it. The coach stands on the table's centre line and swings in the air (it never touches the ball). You stand beside it, facing the same way, so you see the stroke from your own point of view.

### Choose a mode, stroke, and settings: the panel

A panel hangs in the air beside the table, on the side away from the coach. Turn the **laser** on with the left controller's **Y** (**M** on the keyboard), point at a control with the paddle hand's controller and press its **trigger** (with the mouse and a left click on the computer). **Klar** turns the laser off; the panel stays where it is.

- **Spelläge (top-most):** **Titta** (watch the coach), **Öva** (ball feeding), or **Rally** (play against the robot).
- **Träning tab:**
  - **Slagtyp:** Forehand, Forehand drive, Backhand, Backhand drive (selectable in **Titta** and **Öva**; hidden in **Rally**). A stroke without a recording is grey ("ingen tagning ännu").
  - **Träningsinställningar:** **Coach-hastighet** (100 %, 50 % or 25 %), **Bollhastighet** (Långsam, Medel or Snabb), and **Visa coach** (show/hide the ghost coach).
- **Övrigt tab:**
  - **Boll & Visuellt:** **Bollmönster** (Vit, Randig, Tvåfärgad, Spinnprickar), **Bollspår** (spin-colored trail on/off), and **Racket & boll i hand** (hide/show in mixed reality).
  - **Spelhand:** **Vänsterhänt** or **Högerhänt**.
- **Klar:** turn the laser off.

### The three modes

1. **Titta (watch):** the coach repeats the stroke. No balls and the robot rests.
2. **Öva (drill):** balls are fed to you every few seconds. Each ball bounces once on your half of the table and then rises to a height where it is easy to hit. A forehand drill comes to your forehand side and a backhand drill to your backhand side. Your strokes are scored.
3. **Rally:** the robot plays against you. Your strokes are scored.

The coach stays beside you in every mode. In Öva and Rally each stroke gets a score from 0 to 100 and one short tip on the floating message, as text and/or a vibration in the free hand (one long pulse is a good stroke, two short ones mean look at the tip). The paddle path is not drawn.

### VR Controller Controls (Right-Handed)
*Left-handed players have the left and right hand bindings swapped automatically, except the Menu button which stays on the left controller.*

**Paddle Hand (Right):**
- **A**: Next mode: Titta, Öva, Rally, and back
- **B**: Hide or show the coach (or start/stop recording a custom coach clip when `allow_recording` is enabled in `experiment.json`)
- **Thumbstick Click**: Cycle coach playback speed (`100%` / `50%` / `25%`)
- **Trigger**: Switch the ball feed on or off (when the laser is on: click the button you point at)

**Free Hand (Left):**
- **Y**: Laser on or off (the stroke panel)
- **Trigger**: Robot serve
- **Grip**: Hold a ball in hand
- **X**: Show/hide the racket and ball in hand
- **Menu**: Open settings menu
- **Hold Thumbstick (1.5s)**: Start a new participant/experiment session

### Desktop Controls (No Headset)
When running in the Unity Editor without a VR headset, `DesktopRig` activates automatically (press **H** to toggle the on-screen help). The hints on the floating message name the keys instead of the controller buttons.
- **Mouse / Scroll**: Move paddle / adjust paddle distance
- **Right Drag + Arrow Keys (Q/E)**: Look around and move
- **M**: Stroke panel on or off (point with the mouse, **Left Click** to press a button)
- **P**: Next mode (Titta, Öva, Rally)
- **K**: Hide or show the coach (or record if enabled)
- **L**: Cycle coach speed (`100%` / `50%` / `25%`)
- **F**: Ball feed on or off
- **R** or **S**: Robot serve
- **B** / **Space**: Ball in hand / toss
- **G**: Show/hide racket and ball in hand
- **V**: Switch right/left-handed mode
- **N**: Start next test participant session
- **Tab**: Open settings menu (**Left Click** to press buttons)
- **Backspace**: Reset mode, speed, and view

### Coach recordings

The strokes come from clips in `Assets/Resources/GhostCoach/clips/`. A clip belongs to a stroke by its name: `forehand`, `forehand_drive`, `backhand` or `backhand_drive`, optionally followed by digits (`backhand_drive0009`); with several takes of a stroke the highest number is used. Clips are made from QTM exports with `Tools/qtm/qtm_json_to_clip.py` (see `Tools/qtm/README.md`).

## Problems

- Inaccurate hand controller tracking.  This has been the biggest obstacle.  The tracking during fast motions is frequently wrong by more than 10 cm, while the typical table tennis paddle face radius is about 8 cm.  So a motion that should strike the ball in the middle of the paddle completely misses the ball in the VR simulation.

- Hand controller acceleration limit.  Hand controllers on all headsets I have tried prior to Quest 3 have an inertial measurement unit with maximum acceleration of 16g.  It is quite easy to exceed that acceleration in which case tracking is lost producing the wrong paddle motion.  Testing shows that all of these hand controllers have this severe limitation: Meta Quest Pro, Meta Quest 2, Valve Index, Oculus Rift S, Vive Pro, Vive, Oculus Rift.  It appears the Meta Quest 3 is the first system I have tried that has inertial measurement unit with a higher lijmit of 32g from the IMU data sheet.  Testing with this ping pong applications appears to show much more faithful tracking at high accelerations.

- Limited field of view.  Surprisingly the 100 degree field of view of many VR headsets is a very noticeable limitation playing ping pong.  Looking at photos of professional table tennis players serving shows they often are looking at the ball with eye pupils far from the center of the eye.  That makes sense since fast head motions to track the ball would be impractical.  The Quest 3 has binocular overlap of just 80 degrees, while human eyes achieve about 120 degrees.  So in the headset when the ball is outside 40 degrees of the headset pointing direction at most one eye sees the ball.

- Limited frame rate.  The ping pong ball often travels faster than 10 meters per second.  At the typical 72 - 144 Hz refresh rate of VR headsets the ball moves about 10 cm between frames when moving at 10 m/s.  The ball is only 4 cm in diameter, so the motion has the ball jumping with gaps of 6 cm each frame.  This is not visually too apparent, because the brain adapts to it.  But I think it creates subconcious discomfort, possibly because the eye retina no longer perceives a continuous motion and higher level brain processing makes it appear smooth.

Developed since 2016.
