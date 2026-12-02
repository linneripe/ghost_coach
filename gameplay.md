# Gameplay

This file describes the gameplay, training modes, and features implemented in the project.

## Core Table Tennis Features

- **Physics-Based VR Ping Pong:** Targets standalone Meta Quest headsets with support for both **Mixed Reality (Passthrough)** and **Virtual Room (VR)** modes.
- **Robot Opponent:** Serves and returns balls across the table (supports single manual serves and continuous auto-serve).
- **Ball Handling:** Players can spawn/hold a ball in their free hand and toss it to serve.
- **Ergonomics & Setup:**
  - **Right/Left-Handed Support:** Switching handedness automatically mirrors controller bindings and coach demonstrations.
  - **Move Table & Adjust Grip:** Reposition the table in physical space and fine-tune how the paddle sits in the hand.
  - **Hide Hand Visuals:** Toggle visibility of the virtual racket and ball in hand (persisted between sessions, useful in passthrough).
- **Desktop Mode (`DesktopRig`):** Automatically activates in the Unity Editor when no VR headset is connected, allowing full play and testing with mouse and keyboard.

## Ghost Coach Training Loop

Ghost Coach is a training system built on top of the table tennis simulation. A semi-transparent ghost coach, recorded with motion capture, shows a stroke in a loop. The coach stands on the table's centre line and swings in the air; it never touches the ball. The player stands beside it, facing the same way.

### Choosing a mode, stroke, and settings

A panel hangs in the air beside the table. The player turns a laser on (left controller **Y**, **M** on the keyboard), points at a button and clicks with the paddle hand's trigger. The panel is segmented into:
- **Spelläge (top-most):** **Titta**, **Öva**, **Rally**
- **Träning tab:** **Slagtyp** (**Forehand**, **Forehand drive**, **Backhand**, **Backhand drive** — active in **Titta** and **Öva**, hidden in **Rally**; strokes without a recording are grey) and **Träningsinställningar** (**Coach-hastighet** 100% / 50% / 25%, **Bollhastighet** Långsam / Medel / Snabb, and **Visa coach** on/off)
- **Övrigt tab:** **Bollmönster**, **Bollspår**, **Racket & boll i hand**, and **Spelhand** (**Vänsterhänt** / **Högerhänt**)
- **Klar:** turns the laser off.

The coach can be hidden and brought back with the right controller's **B** (**K** on the keyboard).

### The three modes

1. **Titta (watch):** the coach repeats the chosen stroke. No balls are fed and the robot rests.
2. **Öva (drill):** balls are fed to the player every few seconds (`BallFeeder`). Each ball bounces once on the player's half of the table and then rises to a height where it is easy to hit. A forehand drill comes to the forehand side and a backhand drill to the backhand side.
3. **Rally:** the robot plays against the player.

**A** (**P** on the keyboard) steps through the modes. The coach stays beside the player in every mode.

### Stroke scoring (Öva and Rally)

1. After each ball contact the player's swing is compared with the coach's (`StrokeCompare`). The paddle path is not drawn.
2. Each stroke is scored from **0–100** based on:
   - **Path shape** (50%): RMS difference between the player's and the coach's paddle trajectories around contact.
   - **Paddle face angle** (30%): Angle difference at ball contact.
   - **Swing speed** (20%): Ratio of player paddle speed to coach speed at contact.
3. **Coaching feedback:** the score and a single focused tip (e.g. paddle angle, swing speed, or swing direction) are shown on the floating message, paired with optional haptic feedback on the free hand (one long pulse for a good stroke, two short pulses when a tip is given).

## Additional Training & Research Features

- **Ball Feeder (`BallFeeder`):** The Öva mode. Launches balls with mild topspin over the net from above the far end every 3.0 s; each ball bounces once on the player's half. The right controller's trigger (**F** on the keyboard) also switches the feed on and off by hand.
- **Custom Coach Recording (`MotionRecorder`):** When `allow_recording` is enabled in `experiment.json`, players/coaches can record their own motion clips directly in VR.
- **Experiment & Telemetry System (`Experiment`, `ExperimentConfig`):** Supports configurable A/B variant blocks (comparing feedback channels, coach viewing positions, and MR/VR), automatic participant counterbalancing, and per-stroke CSV session logging.
