shader_type canvas_item;

uniform vec4 theme_color : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform float active_amount = 1.0;
uniform float glow_strength = 1.0;
uniform float pulse = 0.0;
uniform float standby_alpha = 0.0;

void fragment() {
	vec2 p = UV * 2.0 - vec2(1.0);
	float r = length(p);
	float ring_r = 0.62;

	float dr = r - ring_r;
	float main_ring = exp(-(dr * dr) / 0.0014);
	float outer_glow = exp(-(dr * dr) / 0.032) * (0.45 + 0.35 * pulse);

	float dr_arc = r - (ring_r + 0.075);
	float ang = (r > 0.0001 ? atan(p.y, p.x) : 0.0) + TIME * 0.7;
	float seg = smoothstep(0.15, 0.45, cos(ang * 3.0));
	float tech_arc = exp(-(dr_arc * dr_arc) / 0.00075) * seg * 0.65;

	float pr = ring_r + (1.0 - pulse) * 0.25;
	float dr_pulse = r - pr;
	float pulse_ring = exp(-(dr_pulse * dr_pulse) / 0.0012) * pulse * 0.75;

	float disc = 1.0 - smoothstep(ring_r - 0.025, ring_r + 0.015, r);
	float edge_fade = 1.0 - smoothstep(0.84, 0.99, r);

	float active_intensity = (main_ring * 0.95 + outer_glow * 0.75 + tech_arc + pulse_ring) * glow_strength;
	float active_a = clamp((disc * 0.48 + active_intensity) * edge_fade, 0.0, 1.0) * active_amount;

	vec3 disc_col = mix(vec3(0.04, 0.06, 0.09), theme_color.rgb, 0.22);
	vec3 ring_col = mix(theme_color.rgb, vec3(1.0), clamp(main_ring * 0.42 + pulse * 0.24, 0.0, 0.65));
	float col_w = clamp(active_intensity, 0.0, 1.0);
	vec3 active_col = mix(disc_col, ring_col, col_w);

	float standby_ring = (main_ring * 0.55 + disc * 0.22) * edge_fade;
	float standby_a = standby_ring * standby_alpha * (1.0 - active_amount);
	vec3 standby_col = vec3(0.42, 0.78, 0.85);

	float total_a = clamp(active_a + standby_a, 0.0, 1.0);
	vec3 final_col = (active_col * active_a + standby_col * standby_a) / max(total_a, 0.0001);
	COLOR = vec4(final_col, total_a);
}
