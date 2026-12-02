using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Balls : MonoBehaviour
{

	public Play play;
	public Ball ball;   // Original ball for duplicating
	public Material white_ball, orange_striped_ball;
	public static readonly string[] pattern_ids = { "white", "orange striped", "two-tone", "spin dots" };
	public static readonly string[] pattern_labels = { "Vit", "Randig", "Tvåfärgad", "Spinnprickar" };

	List<Ball> balls = new List<Ball>();
	int cur_ball;
	public int ball_count = 5;

	public List<Bouncer> bouncers;
	public string current_pattern { get; private set; } = "white";
	public bool trail_enabled { get; private set; }

	Material current_material;
	static Material two_tone_material, spin_dots_material, trail_material;

	// Use this for initialization
	void Start()
	{
		if (current_material == null)
			current_material = white_ball;
		balls.Add(ball);
		apply_material(ball);
		apply_trail(ball);
		cur_ball = 0;
		// The ball placed in the scene starts above the table and would land
		// and lie there until the third ball of the pool is used.  Keep it out
		// of play until new_ball() needs it.
		ball.freeze = true;
		ball.gameObject.SetActive(false);
	}

	public Ball new_ball()
	{
		if (balls.Count < ball_count)
		{
			GameObject bo = Object.Instantiate(ball.gameObject, transform);
			Ball bc = bo.GetComponent<Ball>();
			balls.Add(bc);
			apply_material(bc);
			apply_trail(bc);
			cur_ball = balls.Count - 1;
		}
		else
		{
			cur_ball = (cur_ball + 1) % balls.Count;
		}
		Ball b = balls[cur_ball];
		if (play.ball_held(b))
			return new_ball();
		b.gameObject.SetActive(true);
		b.freeze = false;
		clear_trail(b);
		return b;
	}

	public void move_balls(float delta_t)
	{
		foreach (Ball b in balls)
		{
			BallState bs1 = b.motion;
			BallState bs2 = b.move_ball(delta_t);
			if (bs2 != null)
			{
				BallState bsf = compute_rebounds(bs1, bs2, b);
				b.set_motion(bsf);
			}
		}
	}

	BallState compute_rebounds(BallState bs1, BallState bs2, Ball b)
	{
		// Adjust ball position and velocity for bouncing off paddle, table, floor, net.
		int max_rebounds = 2;
		for (int r = 0; r < max_rebounds; ++r)
		{
			Rebound first_rb = null;
			foreach (Bouncer bn in bouncers)
			{
				Rebound rb = bn.check_for_bounce(bs1, bs2, b.radius, b.inertia_coef);
				if (rb != null && first_rb != null)
				{
					Debug.Log("Hit " + rb.bouncer.gameObject.name + " time " + rb.contact.time.ToString("F7") +
						" and " + first_rb.bouncer.gameObject.name + " time " + first_rb.contact.time.ToString("F7"));
				}

				if (rb != null && (first_rb == null || rb.contact.time < first_rb.contact.time))
					first_rb = rb;
			}
			if (first_rb == null)
				break;
			first_rb.set_ball(b);
			play.ball_bounced(b, first_rb.bouncer);
			bs1 = first_rb.contact;
			bs2 = first_rb.final;
		}
		return bs2;
	}

	public void set_ball_coloring(string name)
	{
		current_pattern = name;
		Material m = white_ball;
		if (name == "orange striped")
			m = orange_striped_ball;
		else if (name == "two-tone")
			m = get_two_tone_material();
		else if (name == "spin dots")
			m = get_spin_dots_material();
		else
			current_pattern = "white";
		current_material = m;
		foreach (Ball b in balls)
			apply_material(b);
	}

	public void set_ball_trail(bool enabled)
	{
		trail_enabled = enabled;
		foreach (Ball b in balls)
		{
			apply_trail(b);
			if (!enabled)
				clear_trail(b);
		}
	}

	public void clear_trail(Ball b)
	{
		if (b == null)
			return;
		TrailRenderer tr = b.GetComponent<TrailRenderer>();
		if (tr != null)
			tr.Clear();
	}

	void apply_material(Ball b)
	{
		if (b == null || current_material == null)
			return;
		MeshRenderer r = b.GetComponent<MeshRenderer>();
		if (r != null)
			r.sharedMaterial = current_material;
	}

	void apply_trail(Ball b)
	{
		if (b == null)
			return;
		TrailRenderer tr = b.GetComponent<TrailRenderer>();
		if (tr == null)
		{
			if (!trail_enabled)
				return;
			tr = b.gameObject.AddComponent<TrailRenderer>();
			tr.time = 0.6f;
			tr.minVertexDistance = 0.01f;
			tr.startWidth = 0.024f;
			tr.endWidth = 0.002f;
			tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			tr.receiveShadows = false;
			tr.sharedMaterial = get_trail_material();
		}
		tr.enabled = trail_enabled;
		if (trail_enabled && b.motion != null)
			b.update_trail_color(b.motion);
	}

	static Material get_trail_material()
	{
		if (trail_material == null)
		{
			Shader s = Shader.Find("Sprites/Default");
			trail_material = (s != null ? new Material(s) : GhostVisuals.material("ghost"));
		}
		return trail_material;
	}

	Material get_two_tone_material()
	{
		if (two_tone_material != null)
			return two_tone_material;
		const int w = 128, h = 64;
		Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
		Color c_white = new Color(0.95f, 0.95f, 0.95f);
		Color c_orange = new Color(1f, 0.36f, 0.06f);
		for (int y = 0; y < h; ++y)
			for (int x = 0; x < w; ++x)
				tex.SetPixel(x, y, x < w / 2 ? c_white : c_orange);
		tex.Apply();
		two_tone_material = create_ball_material(tex);
		return two_tone_material;
	}

	Material get_spin_dots_material()
	{
		if (spin_dots_material != null)
			return spin_dots_material;
		const int w = 128, h = 64;
		Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
		Color c_white = new Color(0.95f, 0.95f, 0.95f);
		Color c_navy = new Color(0.08f, 0.14f, 0.34f);
		Color c_orange = new Color(1f, 0.36f, 0.06f);

		// Asymmetric dots in (u, v) space so rotation around any axis is legible.
		Vector2[] dots = {
			new Vector2(0.12f, 0.25f), new Vector2(0.38f, 0.75f),
			new Vector2(0.62f, 0.28f), new Vector2(0.88f, 0.72f),
			new Vector2(0.50f, 0.16f), new Vector2(0.00f, 0.84f)
		};

		for (int y = 0; y < h; ++y)
		{
			float v = (y + 0.5f) / h;
			for (int x = 0; x < w; ++x)
			{
				float u = (x + 0.5f) / w;
				Color c = c_white;
				// Equatorial band.
				if (Mathf.Abs(v - 0.5f) < 0.06f)
					c = c_navy;
				// Orthogonal meridian band.
				else if (Mathf.Abs(u - 0.25f) < 0.035f || Mathf.Abs(u - 0.75f) < 0.035f)
					c = c_orange;
				else
				{
					for (int i = 0; i < dots.Length; ++i)
					{
						float du = Mathf.Abs(u - dots[i].x);
						if (du > 0.5f) du = 1f - du;
						float dv = v - dots[i].y;
						if (du * du * 4f + dv * dv < 0.009f)
						{
							c = (i % 2 == 0 ? c_orange : c_navy);
							break;
						}
					}
				}
				tex.SetPixel(x, y, c);
			}
		}
		tex.Apply();
		spin_dots_material = create_ball_material(tex);
		return spin_dots_material;
	}

	Material create_ball_material(Texture2D tex)
	{
		Material m = (white_ball != null ? new Material(white_ball) : new Material(Shader.Find("Standard")));
		m.color = Color.white;
		m.mainTexture = tex;
		return m;
	}
}

