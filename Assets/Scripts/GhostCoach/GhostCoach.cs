using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Training flow decided by the team:
//   Phase 1 Coach (watch): the ghost coach swings the chosen stroke in the
//     air on the table's centre line while the player stands beside it,
//     facing the same way, and watches.
//   Phase 2 Path (play): the player plays with the coach's paddle path
//     shown as support, and gets a score and one tip per stroke (PathGuide,
//     StrokeCompare).  The coach stays beside the player.
// The player chooses one of four strokes in the stroke panel (StrokePanel).  It
// hangs in the air beside the table from the start, with the laser on so a
// stroke can be chosen at once.  Left Y turns the laser on and off again (M
// on the keyboard); the laser comes from the paddle hand controller and the
// trigger chooses (the mouse on the keyboard).  Right A switches phase
// (P on the keyboard).  Right B hides or shows the coach (K on the keyboard;
// it starts and stops recording a coach clip if recording is turned on).
// Clicking the right thumbstick (L on the keyboard) changes the coach's
// playback speed.  Left X (G on the keyboard) hides or shows the racket and
// ball in the hand.  Backspace (desktop only) resets phase, speed and view.
// Holding the left thumbstick in (N on the keyboard) starts a session for the
// next test participant (Experiment).
//
// Added at run time to the object holding the PlayerInput so it receives
// the On<Action> messages from PlayControls.inputactions.
public class GhostCoach : MonoBehaviour {

    public enum Phase { Coach, Path }

    // What the player does: watch the coach, drill with balls fed to them, or
    // rally with the robot.  Watching is phase Coach, the others phase Path
    // (the player's strokes are scored).
    public enum TrainingMode { ViewCoach, Drill, Rally }

    public Play play;
    public MotionRecorder recorder;
    public CoachGhost coach_ghost;
    public PathGuide path_guide;
    public HandVisuals hand_visuals;
    public BallFeeder ball_feeder;
    public Table table;
    public Phase phase = Phase.Coach;
    public TrainingMode training_mode = TrainingMode.ViewCoach;
    public int ball_speed_level = 1;     // 0 = Slow, 1 = Medium, 2 = Fast.
    public MotionClip recorded_clip;     // As recorded (or the mock coach).
    public MotionClip coach_clip;        // As shown: mirrored if the player uses the other hand.
    public Experiment experiment;
    public bool allow_recording = false;
    public int stroke = 0;               // The stroke of the clip repeated and followed.
    public List<StrokeDef> strokes = new List<StrokeDef>();   // The strokes to choose from.
    public int stroke_choice = -1;       // Index in strokes of the chosen one.
    public bool coach_visible = true;
    public StrokePanel panel;
    bool player_left_handed;
    bool bindings_set = false;
    bool variant_applied = false;
    Dictionary<MeshRenderer, bool> robot_visible = new Dictionary<MeshRenderer, bool>();

    // A kind of stroke to practice and the clip with it (null if there is no data).
    public class StrokeDef {
        public string id, label;
        public MotionClip clip;
        public bool available { get { return clip != null; } }
    }

    // The four strokes a beginner learns first.  A clip belongs to a stroke when
    // its name is the id, or the id and then only digits (backhand_drive0008).
    static readonly string[,] stroke_names = {
        {"forehand", "Forehand"}, {"forehand_drive", "Forehand drive"},
        {"backhand", "Backhand"}, {"backhand_drive", "Backhand drive"},
    };

    // The number a take ends with (backhand_drive0009 is 9), or -1.
    static int take_number(MotionClip c) {
        int end = c.name.Length, start = end;
        while (start > 0 && char.IsDigit(c.name[start - 1]))
            start -= 1;
        int n;
        return (start < end && int.TryParse(c.name.Substring(start), out n) ? n : -1);
    }

    // The newest take of a stroke: the highest take number.
    public static MotionClip newest_clip(List<MotionClip> clips, string id) {
        MotionClip best = null;
        foreach (MotionClip c in clips)
            if (clip_is(c, id) && (best == null || take_number(c) >= take_number(best)))
                best = c;
        return best;
    }

    static bool clip_is(MotionClip c, string id) {
        string name = c.name.ToLower().Replace(' ', '_');
        if (name == id)
            return true;
        if (!name.StartsWith(id))
            return false;
        foreach (char ch in name.Substring(id.Length))
            if (!char.IsDigit(ch))
                return false;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void create() {
        Buttons buttons = FindFirstObjectByType<Buttons>();
        Play play = FindFirstObjectByType<Play>();
        Table table = FindFirstObjectByType<Table>();
        if (buttons == null || play == null || table == null)
            return;

        GameObject g = buttons.gameObject;
        MotionRecorder recorder = g.AddComponent<MotionRecorder>();
        recorder.enabled = false;         // Hook up references before OnEnable.
        recorder.play = play;
        recorder.table = table.transform;
        Camera head = (play.passthrough_camera != null ? play.passthrough_camera : Camera.main);
        recorder.head = (head != null ? head.transform : null);
        recorder.enabled = true;

        CoachGhost ghost = g.AddComponent<CoachGhost>();
        ghost.play = play;
        ghost.table = table.transform;

        PathGuide guide = g.AddComponent<PathGuide>();
        guide.enabled = false;            // Hook up references before OnEnable.
        guide.play = play;
        guide.table = table.transform;
        guide.enabled = true;

        HandVisuals hands = g.AddComponent<HandVisuals>();
        hands.play = play;

        BallFeeder feeder = g.AddComponent<BallFeeder>();
        feeder.play = play;
        feeder.table = table;

        GhostCoach coach = g.AddComponent<GhostCoach>();
        coach.hand_visuals = hands;
        coach.ball_feeder = feeder;
        coach.play = play;
        coach.recorder = recorder;
        coach.coach_ghost = ghost;
        coach.path_guide = guide;
        coach.table = table;
        guide.stroke_scored += coach.stroke_scored;

        TableSpawn spawn = g.AddComponent<TableSpawn>();
        spawn.play = play;
        spawn.coach = ghost;

        StrokePanel stroke_panel = g.AddComponent<StrokePanel>();
        stroke_panel.play = play;
        stroke_panel.coach = coach;
        coach.panel = stroke_panel;

        ControllerInput controllers = g.AddComponent<ControllerInput>();
        controllers.play = play;
        controllers.buttons = buttons;
        controllers.coach = coach;
    }

    MessagePlate message_plate;

    void Start() {
        // A clip shipped with the app (mocap), else a made-up forehand drive
        // so both phases can be tried.  Only if recording is turned on in
        // experiment.json is a coach recorded on this headset used first.
        ExperimentConfig config = ExperimentConfig.load_or_create();
        allow_recording = config.allow_recording;
        GhostVisuals.show_stand_marker = config.show_stand_marker;
        GhostVisuals.round_racket = config.round_racket;
        GhostVisuals.make_racket_round(play.paddle_hand.held_paddle.transform);
        GhostVisuals.make_racket_round(play.robot.paddle.transform);
        ExperimentState saved_state = ExperimentState.load();
        hand_visuals.apply_hidden(saved_state.hide_hand_visuals);
        if (play.balls != null) {
            play.balls.set_ball_coloring(saved_state.ball_pattern);
            play.balls.set_ball_trail(saved_state.ball_trail);
        }
        if (play.billboard != null)
            message_plate = MessagePlate.attach(play.billboard);
        // The clips shipped with the app, one per stroke.  If none of them is
        // one of the four strokes, the first clip is the coach (or a made-up
        // forehand drive), as before.  A coach recorded on this headset is
        // used first only if recording is turned on in experiment.json.
        List<MotionClip> clips = new List<MotionClip>();
        MotionClip recorded = (allow_recording ? MotionClip.load_latest() : null);
        if (recorded != null)
            clips.Add(recorded);
        else
            clips = MotionClip.load_all_bundled();
        strokes.Clear();
        for (int i = 0 ; i < stroke_names.GetLength(0) ; ++i) {
            StrokeDef d = new StrokeDef();
            d.id = stroke_names[i, 0];
            d.label = stroke_names[i, 1];
            d.clip = newest_clip(clips, d.id);
            strokes.Add(d);
            Debug.Log("GhostCoach stroke " + d.label + ": " + (d.available ? d.clip.name : "no data"));
        }
        experiment = new Experiment(this);
        int first = strokes.FindIndex(d => d.available);
        if (first >= 0) {
            experiment.start_session();
            choose_stroke(first);
            hang_panel();
            open_panel();           // Choose a stroke at once.
        } else {
            MotionClip c = (clips.Count > 0 ? clips[0] : null);
            if (c == null) {
                float ball_radius = (play.ball_in_play != null ? play.ball_in_play.radius : 0.02f);
                c = MockCoach.forehand_drive(table, ball_radius);
            }
            Debug.Log("GhostCoach coach clip " + c.name + " (" + c.source + "), " + c.strokes().Count + " strokes");
            use_clip(c);
            experiment.start_session();
            show_status();
        }
    }

    void OnDestroy() {
        if (experiment != null)
            experiment.end_session();
    }

    // Use the settings of the experiment's current variant.
    void apply_variant() {
        variant_applied = true;
        Variant v = experiment.variant;
        coach_ghost.stand_on_paddle_side = v.coach_on_paddle_side;
        coach_ghost.stand_behind = v.coach_behind;
        if (DesktopRig.active == null)        // The editor has no passthrough.
            play.enable_show_room(v.mixed_reality);
        update_ghost();
    }

    public void new_session() {
        experiment.start_session();
        apply_variant();
        show_message("Ny deltagare " + experiment.participant
                     + (experiment.finished ? "" : "\nBlock " + experiment.block_label));
        play.paddle_hand.wand.haptic_pulses(3, 0.08f, 0.8f, 0.08f);
    }

    // Use a clip as the coach, mirrored when the coach played with the
    // other hand than the player, so the player never has to mirror the
    // movement in their head.
    void set_coach(MotionClip c) {
        recorded_clip = c;
        if (player_left_handed != play.paddle_hand.wand.left || !bindings_set)
            mirror_controller_buttons(play.paddle_hand.wand.left);
        player_left_handed = play.paddle_hand.wand.left;
        if (c != null && c.left_handed != player_left_handed) {
            float top_y;
            coach_clip = c.mirrored(TableSpace.center(table, out top_y).x);
        } else
            coach_clip = c;
        update_ghost();
    }

    // The button bindings in PlayControls.inputactions assume a right
    // handed player: ball and serve on the left (free) hand.  For a left
    // handed player swap every left and right hand binding so the same
    // jobs stay on the same hand, except the menu button, which only the
    // left controller has.
    void mirror_controller_buttons(bool left_handed) {
        bindings_set = true;
        PlayerInput input = GetComponent<PlayerInput>();
        if (input == null || input.actions == null)
            return;
        foreach (InputAction action in input.actions) {
            for (int i = 0 ; i < action.bindings.Count ; ++i) {
                string path = action.bindings[i].path;
                bool handed = (path.Contains("{LeftHand}") || path.Contains("{RightHand}"));
                if (!handed || path.EndsWith("/start"))
                    continue;
                if (left_handed)
                    action.ApplyBindingOverride(i, path.Contains("{LeftHand}")
                                                ? path.Replace("{LeftHand}", "{RightHand}")
                                                : path.Replace("{RightHand}", "{LeftHand}"));
                else
                    action.RemoveBindingOverride(i);
            }
        }
    }

    // The player can switch hand in the settings menu at any time.
    void Update() {
        // After all Start() calls, so the settings menu does not undo it.
        if (!variant_applied && experiment != null)
            apply_variant();
        if (play.paddle_hand.wand.left != player_left_handed) {
            set_coach(recorded_clip);
            show_message(player_left_handed ? "Vänsterhänt: coachen spegelvänd" : "Högerhänt");
            experiment.log_event("hand", player_left_handed ? "left" : "right");
            refresh_panel();
        }
    }

    public void select_training_mode(TrainingMode mode) {
        training_mode = mode;
        phase = (mode == TrainingMode.ViewCoach ? Phase.Coach : Phase.Path);
        // Drilling feeds balls; the other modes do not.
        if (ball_feeder != null) {
            if (mode == TrainingMode.Drill && !ball_feeder.feeding)
                ball_feeder.start_feeding();
            else if (mode != TrainingMode.Drill && ball_feeder.feeding)
                ball_feeder.stop_feeding();
        }
        update_ghost();
        if (coach_clip == null)
            show_message("Ingen coach inspelad än\nTryck B för att spela in");
        else
            show_status();
        // Two short pulses, different from the single pulse of a ball hit.
        play.paddle_hand.wand.haptic_pulses(2, 0.04f, 0.6f, 0.08f);
        experiment.log_event("training_mode", mode.ToString().ToLowerInvariant());
        experiment.log_event("phase", phase == Phase.Coach ? "coach" : "path");
        refresh_panel();
    }

    // Right A: the next mode, Titta, Öva, Rally and back.
    void next_training_mode() {
        select_training_mode((TrainingMode)(((int)training_mode + 1) % 3));
    }

    public void set_ball_speed(int level) {
        ball_speed_level = Mathf.Clamp(level, 0, BallFeeder.speed_presets.Length - 1);
        if (ball_feeder != null)
            ball_feeder.apply_speed_level(ball_speed_level);
        if (play.robot != null)
            play.robot.speed = ball_speed_level;
        sync_settings_rally_speed(ball_speed_level);
        string label = BallFeeder.speed_labels[ball_speed_level];
        show_message("Bollhastighet: " + label);
        experiment.log_event("ball_speed", label.ToLowerInvariant());
        refresh_panel();
    }

    public void change_ball_speed() {
        set_ball_speed((ball_speed_level + 1) % BallFeeder.speed_presets.Length);
    }

    // The ball feed comes to the side the stroke is played on, and the robot
    // plays to it.
    void apply_clip_drill_settings(MotionClip clip) {
        if (clip == null)
            return;
        MotionClip.DrillSide side = MotionClip.default_side(clip.name);
        if (ball_feeder != null)
            ball_feeder.target_side = (side == MotionClip.DrillSide.Forehand ? BallFeeder.TargetSide.Forehand
                                       : (side == MotionClip.DrillSide.Backhand ? BallFeeder.TargetSide.Backhand
                                          : BallFeeder.TargetSide.Player));
        if (play.robot != null) {
            string pattern = (side == MotionClip.DrillSide.Forehand ? "Forehand"
                              : (side == MotionClip.DrillSide.Backhand ? "Backhand" : "Random"));
            int index = System.Array.IndexOf(play.robot.patterns, pattern);
            if (index >= 0)
                play.robot.pattern = index;
        }
    }

    void sync_settings_rally_speed(int level) {
        if (play.settings == null)
            return;
        if (level == 0 && play.settings.rally_slow != null) play.settings.rally_slow.isOn = true;
        else if (level == 1 && play.settings.rally_medium != null) play.settings.rally_medium.isOn = true;
        else if (level == 2 && play.settings.rally_fast != null) play.settings.rally_fast.isOn = true;
    }

    public void refresh_panel() {
        if (panel != null)
            panel.refresh();
    }

    // Use a clip as the coach, repeating its middle stroke (the first and
    // last of a rally are the least even).
    void use_clip(MotionClip c) {
        stroke = coach_ghost.stroke = path_guide.stroke = (c != null ? c.strokes().Count / 2 : 0);
        set_coach(c);
    }

    // Practice one of the four strokes: the coach shows it, and its paddle
    // path is the reference in the play phase.  Keep the menu open so the
    // user can finish adjusting mode or settings before clicking Klar.
    public void choose_stroke(int index) {
        if (index < 0 || index >= strokes.Count || !strokes[index].available)
            return;
        stroke_choice = index;
        use_clip(strokes[index].clip);
        apply_clip_drill_settings(strokes[index].clip);
        if (panel != null)
            panel.refresh();
        if (panel == null || !panel.open)
            show_status();
        // Two quick pulses, the second stronger: a choice, not just a touch.
        play.paddle_hand.wand.haptic_pulses(2, 0.03f, 0.5f, 0.04f);
        Camera head = (play.passthrough_camera != null ? play.passthrough_camera : Camera.main);
        GhostSounds.play("select", head != null ? head.transform.position : Vector3.zero);
        experiment.log_event("stroke_select", strokes[index].id);
    }

    // The text on the billboard: the stroke, what is going on and the buttons
    // that matter now.
    void show_status() {
        string label = (stroke_choice >= 0 ? strokes[stroke_choice].label
                        : (coach_clip != null ? coach_clip.name : ""));
        string what = (training_mode == TrainingMode.ViewCoach ? "Titta på coachen"
                       : (training_mode == TrainingMode.Drill ? "Öva: bollar matas" : "Rally mot roboten"));
        show_message(label + "\n" + what + "\n" + button("A", "P") + ": nästa läge   " + button("Y", "M") + ": byt slag");
    }

    // Name of a button in the hints: the controller button in the headset, the
    // key in desktop mode (mouse and keyboard).
    public static string button(string controller, string key) {
        return (DesktopRig.active != null ? key : controller);
    }

    // Hide the coach, or bring it back.
    public void toggle_coach() {
        coach_visible = !coach_visible;
        update_ghost();
        if (panel != null)
            panel.refresh();
        show_message(coach_visible ? "Coachen är tillbaka" : "Coachen är dold\n" + button("B", "K") + ": visa igen");
        experiment.log_event("coach_visible", coach_visible ? "shown" : "hidden");
    }

    public bool panel_open {
        get { return panel != null && panel.open; }
    }

    // Hang the stroke panel in the air beside the table: next to the player,
    // on the side away from the coach, a little ahead and at eye height, turned
    // toward the player.  It stays there during the game.
    public void hang_panel() {
        if (panel == null || strokes.Count == 0 || !coach_ghost.has_spot)
            return;
        Transform t = table.transform;
        Vector3 spot = coach_ghost.player_spot;
        float top_y;
        float side = (TableSpace.to_table(t, spot).x < TableSpace.center(table, out top_y).x ? -1f : 1f);
        Vector3 position = spot + 1.1f * t.forward + 0.5f * side * t.right + 1.4f * Vector3.up;
        panel.hang(position, spot + 1.5f * Vector3.up);
    }

    public void open_panel() {
        if (panel == null || strokes.Count == 0)
            return;
        if (!panel.hanging)
            hang_panel();
        panel.show();
        show_message(DesktopRig.active != null
                     ? "Peka med musen på ett val\nKlicka: välj   M: stäng"
                     : "Peka på menyn\nAvtryckare: välj   Y: stäng");
    }

    // Stop pointing at the panel; it keeps hanging.
    public void close_panel() {
        if (panel != null && panel.open) {
            panel.close();
            show_status();
        }
    }

    public void toggle_recording() {
        if (!allow_recording) {
            show_message("Inspelning av coach är avstängd\n(allow_recording i experiment.json)");
            return;
        }
        if (!recorder.recording) {
            recorder.start_recording();
            update_ghost();           // Hide the replay and the path, and do not score.
            show_message("Spelar in coach...\nTryck B igen för att sluta");
            play.paddle_hand.wand.haptic_pulses(1, 0.1f, 0.8f, 0f);
            experiment.log_event("recording_start", "");
        } else {
            MotionClip c = recorder.stop_recording();
            experiment.log_event("recording_stop", c != null ? c.name : "not saved: " + recorder.discarded);
            if (c != null) {
                set_coach(c);
                show_message("Sparade " + c.name + "\n" + c.contact_times().Count + " slag, "
                             + c.duration.ToString("F0") + " s");
            } else
                show_message("Ingen coach sparad\n" + recorder.discarded);
            play.paddle_hand.wand.haptic_pulses(3, 0.04f, 0.8f, 0.06f);
            if (c == null)
                update_ghost();
        }
    }

    // The coach stands on the table's centre line beside the player in both
    // phases and swings the chosen stroke in the air.  In phase 1 (watch)
    // the robot rests; in phase 2 (play) the robot plays and the path is
    // shown where the player's racket should go.  Nothing shows while
    // recording.
    void update_ghost() {
        bool live = (coach_clip != null && !recorder.recording);
        if (live)
            coach_ghost.show(coach_clip);        // Also places the player's spot.
        if (!live || !coach_visible)
            coach_ghost.hide();
        update_robot();
        path_guide.offset = coach_ghost.player_shift;
        if (live && phase == Phase.Path)
            path_guide.show(coach_clip);
        else
            path_guide.hide();

        // Without a headset, move the view to where the player should stand.
        // In phase 1 turn halfway toward the coach, who is beside the player
        // and would be outside a flat screen's field of view.
        if (DesktopRig.active != null && live) {
            Vector3 forward = table.transform.forward;
            // The coach is beside the player and would be outside a flat
            // screen's field of view: turn halfway toward the coach.
            Vector3 to_coach = Vector3.ProjectOnPlane(coach_ghost.coach_position - coach_ghost.player_spot, Vector3.up);
            forward = (forward + to_coach.normalized).normalized;
            DesktopRig.active.stand_at(coach_ghost.player_spot, forward);
        }
    }

    // The robot only plays in phase 2, and not while balls are fed: no serve or
    // return, and its paddle is hidden, in phase 1.
    public void update_robot() {
        set_robot(training_mode == TrainingMode.Rally && (ball_feeder == null || !ball_feeder.feeding));
    }

    void set_robot(bool active) {
        play.robot_active = active;
        foreach (MeshRenderer r in play.robot.paddle.GetComponentsInChildren<MeshRenderer>(true)) {
            if (active) {
                bool was;
                if (robot_visible.TryGetValue(r, out was)) {
                    r.enabled = was;
                    robot_visible.Remove(r);
                }
            } else if (!robot_visible.ContainsKey(r)) {
                robot_visible[r] = r.enabled;
                r.enabled = false;
            }
        }
    }

    // Phase 2 feedback after each stroke, as the current variant says: the
    // score and one tip as short text, and/or a vibration in the free hand
    // so it does not mix with the ball hit pulse in the paddle hand.  One
    // long pulse means a good stroke, two short pulses mean look at the tip.
    public void stroke_scored(StrokeScore s) {
        Variant v = experiment.variant;
        // The plate's edge shows how close the stroke was: green, amber or orange.
        show_message(v.feedback_text ? "Score " + s.score + "\n" + s.tip : "",
                     s.score >= StrokeCompare.good_score ? new Color(0.45f, 0.88f, 0.62f)
                     : (s.score >= 0.6f * StrokeCompare.good_score ? new Color(1f, 0.80f, 0.35f) : GlassStyle.accent));
        if (v.feedback_haptic) {
            if (s.score >= StrokeCompare.good_score)
                play.free_hand.wand.haptic_pulses(1, 0.15f, 0.6f, 0f);
            else
                play.free_hand.wand.haptic_pulses(2, 0.05f, 0.8f, 0.08f);
        }
        string block_message = experiment.stroke(s, v.feedback_text, v.feedback_haptic);
        if (block_message != null) {
            apply_variant();
            show_message(block_message);
        }
    }

    // Back to the start: phase 1, normal coach speed, view at the stand
    // marker.  For when buttons have been pressed at random.
    public void reset() {
        recorder.cancel_recording();
        coach_ghost.speed = 0.5f;
        stroke = coach_ghost.stroke = path_guide.stroke = (coach_clip != null ? coach_clip.strokes().Count / 2 : 0);
        coach_visible = true;
        if (panel != null)
            panel.close();
        if (ball_feeder != null && ball_feeder.feeding)
            ball_feeder.stop_feeding();
        phase = Phase.Coach;
        training_mode = TrainingMode.ViewCoach;
        update_ghost();
        show_message("Återställd\nTitta på coachen");
        experiment.log_event("reset", "");
    }

    // Hide or show the racket and the ball in the hand.  Remembered.
    public void toggle_hand_visuals() {
        bool hide = !hand_visuals.hidden;
        hand_visuals.apply_hidden(hide);
        ExperimentState state = ExperimentState.load();
        state.hide_hand_visuals = hide;
        state.save();
        show_message(hide ? "Racket och boll i handen dolda" : "Racket och boll i handen visas");
        experiment.log_event("hand_visuals", hide ? "hidden" : "shown");
        refresh_panel();
    }

    // Switch right/left-handedness from the menu, keeping SettingsUI in sync.
    public void set_left_handed(bool left) {
        if (play == null || play.paddle_hand == null || play.paddle_hand.wand == null)
            return;
        if (play.paddle_hand.wand.left == left)
            return;
        if (play.settings != null && play.settings.righthanded != null && play.settings.lefthanded != null) {
            DesktopRig.set_left_handed(play.settings, left);
        } else {
            Wand pw = (left ? play.left_wand : play.right_wand);
            Wand fw = (left ? play.right_wand : play.left_wand);
            play.paddle_hand.set_hand_wand(pw);
            if (play.free_hand != null)
                play.free_hand.set_hand_wand(fw);
        }
        if (play.paddle_hand.wand.left != player_left_handed) {
            set_coach(recorded_clip);
            show_message(player_left_handed ? "Vänsterhänt: coachen spegelvänd" : "Högerhänt");
            experiment.log_event("hand", player_left_handed ? "left" : "right");
        }
        refresh_panel();
    }

    public void cycle_ball_pattern() {
        if (play == null || play.balls == null)
            return;
        int idx = System.Array.IndexOf(Balls.pattern_ids, play.balls.current_pattern);
        int next = (idx + 1) % Balls.pattern_ids.Length;
        string id = Balls.pattern_ids[next];
        play.balls.set_ball_coloring(id);
        ExperimentState state = ExperimentState.load();
        state.ball_pattern = id;
        state.save();
        show_message("Bollmönster: " + Balls.pattern_labels[next]);
        if (experiment != null)
            experiment.log_event("ball_pattern", id);
        refresh_panel();
    }

    public void toggle_ball_trail() {
        if (play == null || play.balls == null)
            return;
        bool enabled = !play.balls.trail_enabled;
        play.balls.set_ball_trail(enabled);
        ExperimentState state = ExperimentState.load();
        state.ball_trail = enabled;
        state.save();
        show_message("Bollspår: " + (enabled ? "På" : "Av"));
        if (experiment != null)
            experiment.log_event("ball_trail", enabled ? "on" : "off");
        refresh_panel();
    }

    public void change_speed() {
        float s = coach_ghost.next_speed();
        if (panel != null)
            panel.refresh();
        show_message("Coachens hastighet " + Mathf.RoundToInt(100f * s) + " %");
        experiment.log_event("coach_speed", Mathf.RoundToInt(100f * s) + "%");
    }

    void show_message(string text, Color? tint = null) {
        Debug.Log("GhostCoach: " + text.Replace("\n", " "));
        if (play.billboard != null)
            play.billboard.text = text;
        if (message_plate != null)
            message_plate.tint(tint);
    }

    // Input System messages (PlayControls.inputactions, PlayActions map).
    public void OnGhostTogglePhase() {
        if (!ButtonDedup.accept("GhostTogglePhase"))
            return;
        next_training_mode();
    }

    // Right B: hide or show the coach, or record a coach if that is turned on.
    public void OnGhostRecord() {
        if (!ButtonDedup.accept("GhostRecord"))
            return;
        if (allow_recording)
            toggle_recording();
        else
            toggle_coach();
    }

    // Left Y: open or close the stroke panel.
    public void OnGhostMenu() {
        if (!ButtonDedup.accept("GhostMenu"))
            return;
        if (panel_open)
            close_panel();
        else
            open_panel();
    }

    // The trigger of the paddle hand while the panel is open.
    public void OnGhostPanelClick() {
        if (!ButtonDedup.accept("GhostPanelClick"))
            return;
        if (panel != null)
            panel.click();
    }

    public void OnGhostSpeed() {
        if (!ButtonDedup.accept("GhostSpeed"))
            return;
        change_speed();
    }

    public void OnGhostToggleHands() {
        if (!ButtonDedup.accept("GhostToggleHands"))
            return;
        toggle_hand_visuals();
    }

    public void OnGhostReset() {
        reset();
    }

    public void OnGhostNewSession() {
        if (!ButtonDedup.accept("GhostNewSession"))
            return;
        new_session();
    }
}
