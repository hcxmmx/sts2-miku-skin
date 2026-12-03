shader_type canvas_item;

uniform vec4 base_color : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform vec4 tint_top : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform vec4 tint_mid : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform vec4 tint_bot : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform float active_top = 0.0;
uniform float active_mid = 0.0;
uniform float active_bot = 0.0;
uniform float glow_strength = 1.0;

void fragment() {
	float x = UV.x * 2.0 - 1.0;
	float y = UV.y;

	// Edge aperture fades smoothly inside top/bottom projector nozzles.
	float v_edge = smoothstep(0.0, 0.03, y) * (1.0 - smoothstep(0.97, 1.0, y));
	float flare_top = exp(-(y * y) / 0.014);
	float dy_bot = 1.0 - y;
	float flare_bot = exp(-(dy_bot * dy_bot) / 0.014);
	float end_flares = (flare_top + flare_bot) * 0.55;

	// Horizontal light column & crisp side holographic rails.
	float col_core = exp(-(x * x) / 0.28);
	float dx_rail = abs(x) - 0.68;
	float rails = exp(-(dx_rail * dx_rail) / 0.0018) * 0.58;
	float side_fade = 1.0 - smoothstep(0.76, 0.98, abs(x));

	// Scanlines & delicate dual audio waveform threads.
	float scan = 0.78 + 0.22 * sin(y * 96.0 - TIME * 2.0);
	float w1 = sin(y * 12.0 - TIME * 2.2) * 0.18;
	float w2 = cos(y * 18.0 + TIME * 1.7) * 0.12;
	float dw1 = x - w1;
	float dw2 = x - w2;
	float thread1 = exp(-(dw1 * dw1) / 0.0022) * 0.34;
	float thread2 = exp(-(dw2 * dw2) / 0.0016) * 0.24;

	// Gentle rising holographic micro-motes inside the inner column.
	float m1 = sin(x * 11.0 + 0.7) * sin((y + TIME * 0.14) * 26.0);
	float m2 = cos(x * 15.0 - 1.2) * sin((y + TIME * 0.09) * 34.0 + 1.1);
	float motes = (smoothstep(0.88, 0.99, m1) + smoothstep(0.90, 0.99, m2)) * 0.32 * col_core;

	// Blend character official colors smoothly at top/mid/bot zones.
	float d_top = y - 0.18;
	float d_mid = y - 0.50;
	float d_bot = y - 0.82;
	float wt = exp(-(d_top * d_top) / 0.06) * active_top;
	float wm = exp(-(d_mid * d_mid) / 0.06) * active_mid;
	float wb = exp(-(d_bot * d_bot) / 0.06) * active_bot;
	float w_sum = wt + wm + wb;

	vec3 active_tint = base_color.rgb;
	if (w_sum > 0.001) {
		active_tint = (tint_top.rgb * wt + tint_mid.rgb * wm + tint_bot.rgb * wb) / w_sum;
	}
	float active_level = clamp((active_top + active_mid + active_bot) * 0.3333, 0.0, 1.0);
	vec3 beam_col = mix(base_color.rgb, active_tint, clamp(w_sum * 0.85, 0.0, 0.92));
	vec3 final_col = mix(beam_col, vec3(0.88, 1.0, 0.99), clamp(rails * 0.35 + end_flares * 0.28 + (thread1 + thread2) * 0.45, 0.0, 0.75));

	float body = (col_core * (0.34 + 0.18 * active_level) * scan + rails + thread1 + thread2 + motes + end_flares * col_core * 0.52);
	float alpha = clamp(body * v_edge * side_fade * (0.62 + 0.38 * glow_strength), 0.0, 0.72);
	COLOR = vec4(final_col, alpha);
}
