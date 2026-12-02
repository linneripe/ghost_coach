using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Floating laser menu hanging beside the table.  Organized top-to-bottom with
// clear visual segmentation and control affordances:
//   1. Persistent top-most Game Mode selector (Titta / Öva / Rally)
//   2. Segmented Tab Bar separating Training settings (Träning) from Other
//      visual/player settings (Övrigt)
//   3. Conditional Stroke Type grid (shown in Titta & Öva, collapsed in Rally)
//   4. Explicit primary footer action (Klar) and plain controller hint
public class StrokePanel : MonoBehaviour {

    public enum Tab { Training, Other }
    enum ControlKind { Radio, Tab, Stepper, Toggle, Primary }

    public Play play;
    public GhostCoach coach;
    public float distance = 0.9f;          // Meters in front of the head.
    public float drop = 0.1f;              // Meters below the head.
    public float pointer_pitch = 0f;

    // For tests: use this ray instead of the controller or the mouse.
    public bool use_ray = false;
    public Ray ray;

    public bool open { get; private set; }        // Pointing at the panel: laser and clicks.
    public int hover { get; private set; }
    public Tab active_tab { get; private set; } = Tab.Training;

    public bool hanging {
        get { return root != null && root.gameObject.activeSelf; }
    }

    class Item {
        public string name;
        public ControlKind kind;
        public Rect base_rect;             // Panel coordinates before group shift.
        public Rect rect;                  // Live hit-test coordinates in panel space.
        public Transform node;             // Local origin at rect.center.
        public bool visible = true, enabled = true, selected = false;
        public Renderer fill, border, glow;
        public Renderer radio_ring, radio_dot, tab_bar;
        public Renderer switch_track, switch_knob;
        public Renderer[] step_pips;
        public int step_index, step_count;
        public float switch_pos;           // Animated 0 (off) .. 1 (on).
        public float switch_x_center;
        public Color fill_now, border_now, fill_goal, border_goal;
        public Vector3 fill_size, border_size;
        public float press;                // 1 when just pressed, then back to 0.
        public bool painted;
        public TextMesh text, sub, value_text, chevron;
        public System.Action action;
    }

    const float width = 0.66f, height = 1.06f;
    const float content_w = 0.59f;
    const float rally_settings_shift = 0.198f;

    List<Item> items = new List<Item>();
    List<Item> stroke_items = new List<Item>();
    List<Item> mode_items = new List<Item>();
    List<Item> training_settings_items = new List<Item>();
    List<Item> other_items = new List<Item>();

    Item tab_training_item, tab_other_item;
    Item speed_item, ball_speed_item, coach_visible_item;
    Item ball_pattern_item, ball_trail_item, hand_visuals_item;
    Item hand_left_item, hand_right_item;
    static readonly string[] ball_speed_names = { "Långsam", "Medel", "Snabb" };

    Renderer pointer_glow;
    Transform root, dot;
    Transform training_root, stroke_group, rally_banner, training_settings_root, other_root;
    LineRenderer laser;
    Material source, laser_material, text_material;
    TextMesh title, summary_text, footer_hint;

    // Dark glass palette with distinct card containers and warm orange accent.
    static readonly Color card_bg = new Color(0.090f, 0.110f, 0.160f, 0.94f);
    static readonly Color card_border = new Color(0.22f, 0.25f, 0.33f, 0.85f);
    static readonly Color track_bg = new Color(0.045f, 0.055f, 0.085f, 1f);
    static readonly Color tile = new Color(0.145f, 0.168f, 0.225f);
    static readonly Color tile_border = new Color(0.28f, 0.31f, 0.39f);
    static readonly Color tile_hover = new Color(0.24f, 0.275f, 0.36f);
    static readonly Color tile_hover_border = new Color(0.68f, 0.72f, 0.82f);
    static readonly Color tile_selected = new Color(0.23f, 0.265f, 0.355f);
    static readonly Color tile_selected_border = new Color(1f, 0.62f, 0.28f);
    static readonly Color tile_off = new Color(0.10f, 0.115f, 0.15f);
    static readonly Color tile_off_border = new Color(0.17f, 0.19f, 0.24f);
    static readonly Color white_button = new Color(0.94f, 0.94f, 0.96f);
    static readonly Color ink = new Color(0.05f, 0.07f, 0.10f);
    static readonly Color muted = new Color(0.54f, 0.57f, 0.65f);
    static readonly Color soft_text = new Color(0.78f, 0.81f, 0.87f);
    static readonly Color accent = new Color(1f, 0.52f, 0.14f);
    static readonly Color pip_off = new Color(0.25f, 0.28f, 0.35f);
    static readonly Color switch_off = new Color(0.24f, 0.27f, 0.34f);

    public IEnumerable<string> button_names {
        get { foreach (Item i in items) yield return i.name; }
    }

    public bool button_visible(string name) {
        foreach (Item i in items)
            if (i.name == name)
                return i.visible;
        return false;
    }

    // Centre of a button in world coordinates (for tests).
    public Vector3 button_center(string name) {
        foreach (Item i in items)
            if (i.name == name)
                return root.TransformPoint(new Vector3(i.rect.center.x, i.rect.center.y, 0f));
        return root.position;
    }

    void Start() {
        hover = -1;
    }

    public void select_tab(Tab tab) {
        if (active_tab == tab)
            return;
        active_tab = tab;
        hover = -1;
        refresh();
    }

    // Hang the panel in the air at a place, turned toward where the player
    // looks from.  It stays there.
    public void hang(Vector3 position, Vector3 viewed_from) {
        if (root == null)
            build();
        Vector3 forward = Vector3.ProjectOnPlane(position - viewed_from, Vector3.up);
        forward = (forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized);
        root.position = position;
        root.rotation = Quaternion.LookRotation(forward, Vector3.up);
        root.gameObject.SetActive(true);
        refresh();
    }

    // Start pointing at the panel.  If it is not hanging yet it is placed in
    // front of the player, where they are looking.
    public void show() {
        if (root == null || !hanging) {
            Camera head = (play.passthrough_camera != null ? play.passthrough_camera : Camera.main);
            Vector3 forward = Vector3.forward;
            Vector3 position = Vector3.zero;
            if (head != null) {
                forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up);
                position = head.transform.position;
            }
            forward = (forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized);
            hang(position + distance * forward - drop * Vector3.up, position);
        }
        refresh();
        open = true;
        hover = -1;
        laser.gameObject.SetActive(true);
        dot.gameObject.SetActive(true);
    }

    // Stop pointing.  The panel keeps hanging.
    public void close() {
        open = false;
        hover = -1;
        if (root != null) {
            laser.gameObject.SetActive(false);
            dot.gameObject.SetActive(false);
            refresh();
        }
    }

    // Choose what the pointer is on.  Returns whether a button was pressed.
    public bool click() {
        if (!open || hover < 0 || hover >= items.Count || !items[hover].visible || !items[hover].enabled)
            return false;
        items[hover].press = 1f;
        haptic(0.03f, 0.4f);
        GhostSounds.play("click", root.position);
        items[hover].action();
        return true;
    }

    // Update the layout, texts, affordances, and colors from the coach's state.
    public void refresh() {
        if (root == null)
            return;

        layout();

        // Game modes (always visible at top)
        for (int i = 0 ; i < mode_items.Count ; ++i)
            mode_items[i].selected = (i == (int)coach.training_mode);

        // Tabs
        tab_training_item.selected = (active_tab == Tab.Training);
        tab_other_item.selected = (active_tab == Tab.Other);

        // Strokes (when visible in Titta / Öva)
        for (int i = 0 ; i < stroke_items.Count ; ++i) {
            Item item = stroke_items[i];
            bool available = (i < coach.strokes.Count && coach.strokes[i].available);
            item.enabled = available;
            item.selected = (i == coach.stroke_choice);
            item.text.text = coach.strokes[i].label;
            item.sub.text = (available ? "" : "ingen tagning ännu");
            item.text.transform.localPosition = new Vector3(-0.080f, available ? 0f : 0.012f, -0.004f);
        }

        // Training settings
        float speed = coach.coach_ghost.speed;
        int speed_idx = (speed > 0.75f ? 2 : (speed > 0.375f ? 1 : 0));
        speed_item.value_text.text = Mathf.RoundToInt(100f * speed) + " %";
        speed_item.step_index = speed_idx;

        int bs_idx = Mathf.Clamp(coach.ball_speed_level, 0, ball_speed_names.Length - 1);
        ball_speed_item.value_text.text = ball_speed_names[bs_idx];
        ball_speed_item.step_index = bs_idx;

        bool coach_on = coach.coach_visible;
        coach_visible_item.selected = coach_on;
        coach_visible_item.value_text.text = (coach_on ? "På" : "Av");

        // Other settings
        if (play != null && play.balls != null) {
            int p_idx = Mathf.Clamp(System.Array.IndexOf(Balls.pattern_ids, play.balls.current_pattern),
                                    0, Balls.pattern_labels.Length - 1);
            ball_pattern_item.value_text.text = Balls.pattern_labels[p_idx];
            ball_pattern_item.step_index = p_idx;

            bool trail_on = play.balls.trail_enabled;
            ball_trail_item.selected = trail_on;
            ball_trail_item.value_text.text = (trail_on ? "På" : "Av");
        }
        bool hands_on = (coach.hand_visuals == null || !coach.hand_visuals.hidden);
        hand_visuals_item.selected = hands_on;
        hand_visuals_item.value_text.text = (hands_on ? "På" : "Av");

        bool left = (play != null && play.paddle_hand != null && play.paddle_hand.wand != null && play.paddle_hand.wand.left);
        hand_left_item.selected = left;
        hand_right_item.selected = !left;

        // Header summary & footer hint
        string mode_label = (coach.training_mode == GhostCoach.TrainingMode.ViewCoach ? "Titta"
                             : (coach.training_mode == GhostCoach.TrainingMode.Drill ? "Öva" : "Rally"));
        string stroke_label = (coach.training_mode == GhostCoach.TrainingMode.Rally ? "Fri mot robot"
                               : (coach.stroke_choice >= 0 && coach.stroke_choice < coach.strokes.Count
                                  ? coach.strokes[coach.stroke_choice].label : ""));
        summary_text.text = (string.IsNullOrEmpty(stroke_label) ? mode_label : mode_label + " · " + stroke_label);
        footer_hint.text = (DesktopRig.active != null
                            ? "M: Öppna/stäng   Klicka: Välj   P: Nästa läge"
                            : "Y: Öppna/stäng   Avtryckare: Välj   A: Nästa läge");

        paint();
    }

    // Show/hide tab roots and conditional stroke section, and keep hit-test
    // rects synchronized with visual transforms.
    void layout() {
        bool in_training = (active_tab == Tab.Training);
        bool show_strokes = (coach.training_mode != GhostCoach.TrainingMode.Rally);

        if (training_root != null)
            training_root.gameObject.SetActive(in_training);
        if (other_root != null)
            other_root.gameObject.SetActive(!in_training);
        if (stroke_group != null)
            stroke_group.gameObject.SetActive(in_training && show_strokes);
        if (rally_banner != null)
            rally_banner.gameObject.SetActive(in_training && !show_strokes);

        foreach (Item item in stroke_items)
            item.visible = (in_training && show_strokes);
        foreach (Item item in other_items)
            item.visible = !in_training;

        // Position strokes so forehand stays on the paddle hand's side.
        bool left_handed = (play != null && play.paddle_hand != null && play.paddle_hand.wand != null && play.paddle_hand.wand.left);
        for (int i = 0 ; i < stroke_items.Count ; ++i) {
            bool backhand = (i >= 2);
            float side = (backhand != left_handed ? -1f : 1f);
            float x = side * 0.146f;
            float y = (i % 2 == 0 ? 0.094f : -0.018f);
            Item item = stroke_items[i];
            item.rect = new Rect(x - 0.5f * item.base_rect.width, y - 0.5f * item.base_rect.height,
                                 item.base_rect.width, item.base_rect.height);
            item.node.localPosition = new Vector3(x, y, 0f);
        }

        // Slide Training Settings card up cleanly when Stroke Type is hidden in Rally mode.
        float settings_y = (show_strokes ? 0f : rally_settings_shift);
        if (training_settings_root != null)
            training_settings_root.localPosition = new Vector3(0f, settings_y, 0f);
        foreach (Item item in training_settings_items) {
            item.visible = in_training;
            item.rect = new Rect(item.base_rect.x, item.base_rect.y + settings_y,
                                 item.base_rect.width, item.base_rect.height);
        }

        if (hover >= 0 && hover < items.Count && !items[hover].visible)
            hover = -1;
    }

    void paint() {
        for (int i = 0 ; i < items.Count ; ++i) {
            Item item = items[i];
            if (!item.visible)
                continue;
            bool hovered = (i == hover && item.enabled);
            Color fill = tile, border = tile_border, text = Color.white;
            if (item.kind == ControlKind.Primary) {
                fill = (hovered ? Color.white : white_button);
                border = (hovered ? accent : white_button);
                text = ink;
            } else if (item.kind == ControlKind.Tab) {
                fill = (item.selected ? tile_selected : (hovered ? tile_hover : track_bg));
                border = (item.selected ? tile_border : (hovered ? tile_hover_border : track_bg));
                text = (item.selected || hovered ? Color.white : muted);
            } else if (!item.enabled) {
                fill = tile_off;
                border = tile_off_border;
                text = muted;
            } else if (hovered) {
                fill = tile_hover;
                border = tile_hover_border;
            } else if (item.selected && item.kind == ControlKind.Radio) {
                fill = tile_selected;
                border = tile_selected_border;
            }

            item.fill_goal = fill;
            item.border_goal = border;
            if (!item.painted) {
                item.painted = true;
                item.fill_now = fill;
                item.border_now = border;
                item.switch_pos = (item.selected ? 1f : 0f);
                apply(item);
            }

            if (item.glow != null)
                item.glow.enabled = (item.kind == ControlKind.Radio && item.selected && item.enabled);
            if (item.radio_ring != null)
                item.radio_ring.material.color = (item.selected && item.enabled ? accent : (item.enabled ? soft_text : muted));
            if (item.radio_dot != null)
                item.radio_dot.enabled = (item.selected && item.enabled);
            if (item.tab_bar != null)
                item.tab_bar.enabled = item.selected;

            if (item.step_pips != null)
                for (int p = 0 ; p < item.step_pips.Length ; ++p)
                    item.step_pips[p].material.color = (p <= item.step_index ? accent : pip_off);

            if (item.switch_track != null)
                item.switch_track.material.color = (item.selected ? accent : switch_off);

            item.text.color = text;
            if (item.sub != null)
                item.sub.color = (item.enabled ? soft_text : muted);
            if (item.value_text != null)
                item.value_text.color = (item.kind == ControlKind.Toggle && !item.selected ? muted : Color.white);
            if (item.chevron != null)
                item.chevron.color = (hovered ? Color.white : soft_text);
        }
    }

    void apply(Item item) {
        item.fill.material.color = item.fill_now;
        item.border.material.color = item.border_now;
        float k = 1f - 0.04f * item.press;
        item.fill.transform.localScale = new Vector3(item.fill_size.x * k, item.fill_size.y * k, 1f);
        item.border.transform.localScale = new Vector3(item.border_size.x * k, item.border_size.y * k, 1f);
        if (item.switch_knob != null) {
            float x = item.switch_x_center + Mathf.Lerp(-0.016f, 0.016f, item.switch_pos);
            item.switch_knob.transform.localPosition = new Vector3(x, 0f, 0.0003f);
        }
    }

    // Colors and toggle knobs ease smoothly to their goal states.
    void animate() {
        float ease = 1f - Mathf.Exp(-18f * Time.deltaTime);
        foreach (Item item in items) {
            if (!item.visible)
                continue;
            item.fill_now = Color.Lerp(item.fill_now, item.fill_goal, ease);
            item.border_now = Color.Lerp(item.border_now, item.border_goal, ease);
            item.switch_pos = Mathf.Lerp(item.switch_pos, item.selected ? 1f : 0f, ease);
            item.press = Mathf.Max(0f, item.press - Time.deltaTime / 0.15f);
            apply(item);
        }
    }

    void Update() {
        if (!hanging)
            return;
        animate();
        if (!open)
            return;
        Ray r;
        if (!pointer(out r)) {
            laser.enabled = false;
            dot.gameObject.SetActive(false);
            return;
        }
        laser.enabled = true;
        int found = -1;
        float t;
        Vector3 end = r.origin + 2f * r.direction;
        Vector2 local;
        if (hit_panel(r, out t, out local)) {
            end = r.origin + t * r.direction;
            for (int i = 0 ; i < items.Count ; ++i)
                if (items[i].visible && items[i].rect.Contains(local)) {
                    found = i;
                    break;
                }
        }
        bool interactive = (found >= 0 && items[found].visible && items[found].enabled);
        pointer_glow.enabled = interactive;
        pointer_glow.transform.position = end;
        pointer_glow.transform.rotation = root.rotation;
        dot.GetComponent<MeshRenderer>().material.color = (interactive ? accent : soft_text);
        if (found != hover) {
            hover = found;
            paint();
            if (interactive)
                haptic(0.02f, 0.2f);
        }
        laser.positionCount = 2;
        laser.SetPosition(0, r.origin);
        laser.SetPosition(1, end);
        dot.gameObject.SetActive(true);
        dot.position = end;
    }

    bool hit_panel(Ray r, out float t, out Vector2 local) {
        t = 0f;
        local = Vector2.zero;
        float denominator = Vector3.Dot(root.forward, r.direction);
        if (Mathf.Abs(denominator) < 1e-5f)
            return false;
        t = Vector3.Dot(root.position - r.origin, root.forward) / denominator;
        if (t < 0f)
            return false;
        Vector3 p = root.InverseTransformPoint(r.origin + t * r.direction);
        local = new Vector2(p.x, p.y);
        return Mathf.Abs(p.x) <= 0.5f * width && Mathf.Abs(p.y) <= 0.5f * height;
    }

    bool pointer(out Ray r) {
        r = ray;
        if (use_ray)
            return true;
        if (DesktopRig.active != null) {
            Camera head = (play.passthrough_camera != null ? play.passthrough_camera : Camera.main);
            if (head == null || Mouse.current == null)
                return false;
            r = head.ScreenPointToRay(Mouse.current.position.ReadValue());
            return true;
        }
        Vector3 p;
        Quaternion q;
        if (!play.paddle_hand.wand.pose(out p, out q))
            return false;
        r = new Ray(p, q * Quaternion.Euler(pointer_pitch, 0f, 0f) * Vector3.forward);
        return true;
    }

    void haptic(float duration, float strength) {
        play.paddle_hand.wand.haptic_pulse(duration, strength);
    }

    // ---- building shapes and groups

    Renderer shape(string name, Texture2D texture, float x, float y, float w, float h, Color c, int queue, float z, Transform parent = null) {
        Material m = new Material(source);
        m.mainTexture = texture;
        m.color = c;
        m.renderQueue = queue;
        m.SetFloat("_Glossiness", 0f);
        m.SetFloat("_Metallic", 0f);
        Transform t = GhostVisuals.primitive(PrimitiveType.Quad, name, m, parent != null ? parent : root);
        t.localPosition = new Vector3(x, y, z);
        t.localScale = new Vector3(w, h, 1f);
        return t.GetComponent<MeshRenderer>();
    }

    Renderer rect_shape(string name, float x, float y, float w, float h, float radius, Color c, int queue, float z, Transform parent = null) {
        return shape(name, GlassStyle.rounded(w, h, radius, 0f), x, y, w, h, c, queue, z, parent);
    }

    Transform make_group(string name, Transform parent = null) {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent != null ? parent : root, false);
        return g.transform;
    }

    void make_card(string name, float y, float h, string heading_text, Transform parent) {
        const float edge = 0.002f;
        rect_shape(name + " border", 0f, y, content_w + 2f * edge, h + 2f * edge, 0.026f, card_border, 3003, 0.0033f, parent);
        rect_shape(name + " bg", 0f, y, content_w, h, 0.024f, card_bg, 3004, 0.0030f, parent);
        if (!string.IsNullOrEmpty(heading_text)) {
            TextMesh hdr = make_text(heading_text, new Vector3(-0.5f * content_w + 0.020f, y + 0.5f * h - 0.020f, -0.004f), 0.0022f, parent);
            hdr.anchor = TextAnchor.MiddleLeft;
            hdr.alignment = TextAlignment.Left;
            hdr.fontStyle = FontStyle.Bold;
            hdr.color = muted;
        }
    }

    void divider(float y, float w, int queue) {
        rect_shape("divider", 0f, y, w, 0.002f, 0f, new Color(1f, 1f, 1f, 0.12f), queue, 0.0036f);
    }

    // ---- building the panel

    void build() {
        source = GhostVisuals.material("ghost");
        laser_material = new Material(source);
        laser_material.color = accent;
        laser_material.renderQueue = 3030;

        root = new GameObject("StrokePanel").transform;
        rect_shape("panel edge", 0f, 0f, width, height, 0.048f, GlassStyle.glass_edge, 3000, 0.0045f);
        rect_shape("panel surface", 0f, 0f, width - 0.006f, height - 0.006f, 0.045f, new Color(0.065f, 0.08f, 0.115f, 0.97f), 3001, 0.0040f);

        // Header
        title = make_text("GhostCoach", new Vector3(-0.290f, 0.482f, -0.004f), 0.0038f);
        title.fontStyle = FontStyle.Bold;
        title.anchor = TextAnchor.MiddleLeft;
        title.alignment = TextAlignment.Left;
        summary_text = make_text("", new Vector3(0.290f, 0.482f, -0.004f), 0.0024f);
        summary_text.anchor = TextAnchor.MiddleRight;
        summary_text.alignment = TextAlignment.Right;
        summary_text.color = soft_text;
        divider(0.452f, content_w, 3002);

        // 1. Top-most persistent card: SPELLÄGE (Game Mode)
        make_card("mode card", 0.3625f, 0.155f, "SPELLÄGE", root);
        string[,] modes = {
            { "mode view",  "Titta", "Se coachen" },
            { "mode drill", "Öva",   "Bollmatning" },
            { "mode rally", "Rally", "Mot robot" }
        };
        for (int i = 0 ; i < 3 ; ++i) {
            GhostCoach.TrainingMode mode = (GhostCoach.TrainingMode)i;
            float x = (i - 1) * 0.192f;
            Item item = make_mode_tile(modes[i, 0], new Rect(x - 0.089f, 0.342f - 0.048f, 0.178f, 0.096f),
                                       modes[i, 1], modes[i, 2], () => coach.select_training_mode(mode));
            mode_items.Add(item);
        }

        // 2. Segmented Tab Bar: Träning | Övrigt
        rect_shape("tab track", 0f, 0.236f, content_w, 0.064f, 0.020f, track_bg, 3004, 0.0030f);
        tab_training_item = make_tab("tab training", new Rect(-0.1465f - 0.1425f, 0.236f - 0.026f, 0.285f, 0.052f),
                                     "Träning", () => select_tab(Tab.Training));
        tab_other_item = make_tab("tab other", new Rect(0.1465f - 0.1425f, 0.236f - 0.026f, 0.285f, 0.052f),
                                  "Övrigt", () => select_tab(Tab.Other));

        // 3. Tab 1: Träning (Stroke Type + Training Settings)
        training_root = make_group("TrainingTab");

        stroke_group = make_group("StrokeGroup", training_root);
        make_card("stroke card", 0.051f, 0.270f, "SLAGTYP", stroke_group);
        for (int i = 0 ; i < coach.strokes.Count ; ++i) {
            int index = i;
            Rect r = new Rect(0f, 0f, 0.270f, 0.096f);
            Item item = make_stroke_tile("stroke " + coach.strokes[i].id, r, coach.strokes[i].label,
                                         () => coach.choose_stroke(index), stroke_group);
            stroke_items.Add(item);
        }

        rally_banner = make_group("RallyBanner", training_root);
        make_card("rally info", 0.150f, 0.072f, null, rally_banner);
        TextMesh rally_note = make_text("Rally-läge: roboten spelar fritt (inget slagval)", new Vector3(0f, 0.150f, -0.004f), 0.0024f, rally_banner);
        rally_note.color = soft_text;

        training_settings_root = make_group("TrainingSettingsGroup", training_root);
        make_card("training settings card", -0.258f, 0.308f, "TRÄNINGSINSTÄLLNINGAR", training_settings_root);
        speed_item = make_stepper_row("speed", new Rect(-0.277f, -0.182f - 0.038f, 0.554f, 0.076f),
                                      "Coach-hastighet", 3, () => coach.change_speed(), training_settings_root);
        ball_speed_item = make_stepper_row("ball speed", new Rect(-0.277f, -0.270f - 0.038f, 0.554f, 0.076f),
                                           "Bollhastighet", 3, () => coach.change_ball_speed(), training_settings_root);
        coach_visible_item = make_toggle_row("coach visible", new Rect(-0.277f, -0.358f - 0.038f, 0.554f, 0.076f),
                                             "Visa coach", "Spökbild vid bordet", () => coach.toggle_coach(), training_settings_root);
        training_settings_items.Add(speed_item);
        training_settings_items.Add(ball_speed_item);
        training_settings_items.Add(coach_visible_item);

        // 4. Tab 2: Övrigt (Ball & Visuals + Handedness)
        other_root = make_group("OtherTab");
        make_card("visuals card", 0.032f, 0.308f, "BOLL & VISUELLT", other_root);
        ball_pattern_item = make_stepper_row("ball pattern", new Rect(-0.277f, 0.108f - 0.038f, 0.554f, 0.076f),
                                             "Bollmönster", Balls.pattern_ids.Length, () => coach.cycle_ball_pattern(), other_root);
        ball_trail_item = make_toggle_row("ball trail", new Rect(-0.277f, 0.020f - 0.038f, 0.554f, 0.076f),
                                          "Bollspår", "Färg visar skruv", () => coach.toggle_ball_trail(), other_root);
        hand_visuals_item = make_toggle_row("hand visuals", new Rect(-0.277f, -0.068f - 0.038f, 0.554f, 0.076f),
                                            "Racket & boll i hand", "Dölj vid mixed reality", () => coach.toggle_hand_visuals(), other_root);

        make_card("handedness card", -0.219f, 0.154f, "SPELHAND", other_root);
        hand_left_item = make_hand_tile("hand left", new Rect(-0.146f - 0.135f, -0.232f - 0.039f, 0.270f, 0.078f),
                                        "Vänsterhänt", () => coach.set_left_handed(true), other_root);
        hand_right_item = make_hand_tile("hand right", new Rect(0.146f - 0.135f, -0.232f - 0.039f, 0.270f, 0.078f),
                                         "Högerhänt", () => coach.set_left_handed(false), other_root);

        other_items.Add(ball_pattern_item);
        other_items.Add(ball_trail_item);
        other_items.Add(hand_visuals_item);
        other_items.Add(hand_left_item);
        other_items.Add(hand_right_item);

        // 5. Footer: plain hint text (no button-like boxes) + isolated primary Klar button
        divider(-0.426f, content_w, 3002);
        footer_hint = make_text("", new Vector3(-0.290f, -0.472f, -0.004f), 0.0022f);
        footer_hint.anchor = TextAnchor.MiddleLeft;
        footer_hint.alignment = TextAlignment.Left;
        footer_hint.color = muted;

        Item close = make_base_tile("close", ControlKind.Primary, new Rect(0.205f - 0.090f, -0.472f - 0.033f, 0.180f, 0.066f),
                                    0.020f, () => coach.close_panel(), root);
        close.text = make_text("Klar", new Vector3(0f, 0f, -0.004f), 0.0036f, close.node);
        close.text.fontStyle = FontStyle.Bold;

        laser = GhostVisuals.line("panel laser", laser_material, 0.003f, transform);
        dot = GhostVisuals.primitive(PrimitiveType.Sphere, "panel laser dot", laser_material, transform);
        dot.localScale = 0.02f * Vector3.one;
        pointer_glow = GlassStyle.quad("laser glow", transform, source, GlassStyle.rounded(0.02f, 0.02f, 0.01f, 0.03f),
                                       new Color(accent.r, accent.g, accent.b, 0.6f), 3029);
        pointer_glow.transform.localScale = 0.08f * Vector3.one;
        pointer_glow.enabled = false;
        root.gameObject.SetActive(false);
        laser.gameObject.SetActive(false);
        dot.gameObject.SetActive(false);
    }

    // ---- control builders (every shape placed in item.node local space)

    Item make_base_tile(string name, ControlKind kind, Rect rect, float radius, System.Action action, Transform parent) {
        Item item = new Item();
        item.name = name;
        item.kind = kind;
        item.base_rect = rect;
        item.rect = rect;
        item.action = action;
        item.node = make_group("item " + name, parent);
        item.node.localPosition = new Vector3(rect.center.x, rect.center.y, 0f);

        const float edge = 0.0025f;
        item.border = rect_shape(name + " border", 0f, 0f, rect.width + 2f * edge, rect.height + 2f * edge,
                                 radius + edge, tile_border, 3008, 0.002f, item.node);
        item.fill = rect_shape(name, 0f, 0f, rect.width, rect.height, radius, tile, 3010, 0.001f, item.node);
        item.fill_size = new Vector3(rect.width, rect.height, 1f);
        item.border_size = new Vector3(rect.width + 2f * edge, rect.height + 2f * edge, 1f);
        items.Add(item);
        return item;
    }

    void add_radio_indicator(Item item, float x, float y, float diameter) {
        float r = 0.5f * diameter;
        item.radio_ring = rect_shape(item.name + " ring", x, y, diameter, diameter, r, soft_text, 3012, 0.0006f, item.node);
        item.radio_dot = rect_shape(item.name + " dot", x, y, 0.55f * diameter, 0.55f * diameter, 0.275f * diameter,
                                    Color.white, 3013, 0.0004f, item.node);
    }

    Item make_mode_tile(string name, Rect rect, string label, string sublabel, System.Action action) {
        Item item = make_base_tile(name, ControlKind.Radio, rect, 0.020f, action, root);
        item.glow = shape("glow", GlassStyle.rounded(rect.width, rect.height, 0.020f, 0.025f),
                          0f, 0f, rect.width + 0.05f, rect.height + 0.05f,
                          new Color(accent.r, accent.g, accent.b, 0.45f), 3006, 0.0026f, item.node);
        add_radio_indicator(item, 0.5f * rect.width - 0.022f, 0.018f, 0.020f);
        item.text = make_text(label, new Vector3(-0.5f * rect.width + 0.016f, 0.016f, -0.004f), 0.0033f, item.node);
        item.text.anchor = TextAnchor.MiddleLeft;
        item.text.alignment = TextAlignment.Left;
        item.text.fontStyle = FontStyle.Bold;
        item.sub = make_text(sublabel, new Vector3(-0.5f * rect.width + 0.016f, -0.020f, -0.004f), 0.0021f, item.node);
        item.sub.anchor = TextAnchor.MiddleLeft;
        item.sub.alignment = TextAlignment.Left;
        return item;
    }

    Item make_tab(string name, Rect rect, string label, System.Action action) {
        Item item = make_base_tile(name, ControlKind.Tab, rect, 0.016f, action, root);
        item.text = make_text(label, new Vector3(0f, 0.002f, -0.004f), 0.0031f, item.node);
        item.text.fontStyle = FontStyle.Bold;
        item.tab_bar = rect_shape(name + " bar", 0f, -0.5f * rect.height + 0.004f, 0.16f, 0.004f, 0.002f,
                                  accent, 3013, 0.0005f, item.node);
        return item;
    }

    Item make_stroke_tile(string name, Rect rect, string label, System.Action action, Transform parent) {
        Item item = make_base_tile(name, ControlKind.Radio, rect, 0.020f, action, parent);
        item.glow = shape("glow", GlassStyle.rounded(rect.width, rect.height, 0.020f, 0.025f),
                          0f, 0f, rect.width + 0.05f, rect.height + 0.05f,
                          new Color(accent.r, accent.g, accent.b, 0.45f), 3006, 0.0026f, item.node);
        add_radio_indicator(item, -0.5f * rect.width + 0.026f, 0f, 0.022f);
        item.text = make_text(label, new Vector3(-0.080f, 0f, -0.004f), 0.0032f, item.node);
        item.text.anchor = TextAnchor.MiddleLeft;
        item.text.alignment = TextAlignment.Left;
        item.sub = make_text("", new Vector3(-0.080f, -0.020f, -0.004f), 0.0020f, item.node);
        item.sub.anchor = TextAnchor.MiddleLeft;
        item.sub.alignment = TextAlignment.Left;
        return item;
    }

    Item make_hand_tile(string name, Rect rect, string label, System.Action action, Transform parent) {
        Item item = make_base_tile(name, ControlKind.Radio, rect, 0.018f, action, parent);
        item.glow = shape("glow", GlassStyle.rounded(rect.width, rect.height, 0.018f, 0.022f),
                          0f, 0f, rect.width + 0.044f, rect.height + 0.044f,
                          new Color(accent.r, accent.g, accent.b, 0.45f), 3006, 0.0026f, item.node);
        add_radio_indicator(item, -0.5f * rect.width + 0.026f, 0f, 0.022f);
        item.text = make_text(label, new Vector3(-0.080f, 0f, -0.004f), 0.0030f, item.node);
        item.text.anchor = TextAnchor.MiddleLeft;
        item.text.alignment = TextAlignment.Left;
        return item;
    }

    Item make_stepper_row(string name, Rect rect, string label, int steps, System.Action action, Transform parent) {
        Item item = make_base_tile(name, ControlKind.Stepper, rect, 0.016f, action, parent);
        float left_x = -0.5f * rect.width + 0.022f;
        item.text = make_text(label, new Vector3(left_x, 0.011f, -0.004f), 0.0030f, item.node);
        item.text.anchor = TextAnchor.MiddleLeft;
        item.text.alignment = TextAlignment.Left;

        item.step_count = steps;
        item.step_pips = new Renderer[steps];
        float pip_w = 0.028f, pip_h = 0.007f, pip_gap = 0.006f;
        for (int p = 0 ; p < steps ; ++p) {
            float px = left_x + 0.5f * pip_w + p * (pip_w + pip_gap);
            item.step_pips[p] = rect_shape(name + " pip " + p, px, -0.016f, pip_w, pip_h, 0.0035f,
                                           pip_off, 3012, 0.0005f, item.node);
        }

        item.value_text = make_text("", new Vector3(0.5f * rect.width - 0.046f, 0f, -0.004f), 0.0030f, item.node);
        item.value_text.anchor = TextAnchor.MiddleRight;
        item.value_text.alignment = TextAlignment.Right;
        item.value_text.fontStyle = FontStyle.Bold;

        item.chevron = make_text(">", new Vector3(0.5f * rect.width - 0.022f, 0f, -0.004f), 0.0030f, item.node);
        item.chevron.anchor = TextAnchor.MiddleCenter;
        item.chevron.fontStyle = FontStyle.Bold;
        return item;
    }

    Item make_toggle_row(string name, Rect rect, string label, string sublabel, System.Action action, Transform parent) {
        Item item = make_base_tile(name, ControlKind.Toggle, rect, 0.016f, action, parent);
        float left_x = -0.5f * rect.width + 0.022f;
        item.text = make_text(label, new Vector3(left_x, 0.011f, -0.004f), 0.0030f, item.node);
        item.text.anchor = TextAnchor.MiddleLeft;
        item.text.alignment = TextAlignment.Left;
        item.sub = make_text(sublabel, new Vector3(left_x, -0.016f, -0.004f), 0.0021f, item.node);
        item.sub.anchor = TextAnchor.MiddleLeft;
        item.sub.alignment = TextAlignment.Left;

        item.switch_x_center = 0.5f * rect.width - 0.056f;
        item.switch_track = rect_shape(name + " track", item.switch_x_center, 0f, 0.068f, 0.034f, 0.017f,
                                       switch_off, 3012, 0.0006f, item.node);
        item.switch_knob = rect_shape(name + " knob", item.switch_x_center, 0f, 0.026f, 0.026f, 0.013f,
                                      Color.white, 3014, 0.0003f, item.node);

        item.value_text = make_text("Av", new Vector3(item.switch_x_center - 0.048f, 0f, -0.004f), 0.0025f, item.node);
        item.value_text.anchor = TextAnchor.MiddleRight;
        item.value_text.alignment = TextAlignment.Right;
        return item;
    }

    TextMesh make_text(string text, Vector3 local_position, float character_size, Transform parent = null) {
        GameObject g = new GameObject("text " + text);
        g.transform.SetParent(parent != null ? parent : root, false);
        g.transform.localPosition = local_position;
        TextMesh t = g.AddComponent<TextMesh>();
        TextMesh reference = play.billboard;
        if (reference != null) {
            t.font = reference.font;
            if (text_material == null) {
                text_material = new Material(reference.GetComponent<MeshRenderer>().sharedMaterial);
                text_material.renderQueue = 3020;
            }
            g.GetComponent<MeshRenderer>().sharedMaterial = text_material;
        }
        t.text = text;
        t.anchor = TextAnchor.MiddleCenter;
        t.alignment = TextAlignment.Center;
        t.fontSize = 64;
        t.characterSize = character_size;
        t.color = Color.white;
        return t;
    }
}
