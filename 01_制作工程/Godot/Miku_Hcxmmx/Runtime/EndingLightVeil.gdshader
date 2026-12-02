shader_type canvas_item;

uniform float bloom : hint_range(0.0, 1.0) = 0.0;
uniform float release : hint_range(0.0, 1.0) = 0.0;
uniform vec2 origin = vec2(0.34, 0.56);
uniform float aspect = 1.7778;

void fragment() {
	vec2 aspect_scale = vec2(aspect, 1.0);
	float d_origin = length((UV - origin) * aspect_scale);
	float expand_r = mix(-0.22, 1.95, bloom);
	float cover = 1.0 - smoothstep(expand_r - 0.52, expand_r + 0.06, d_origin);
	float rim = smoothstep(expand_r - 0.55, expand_r - 0.14, d_origin)
		* (1.0 - smoothstep(expand_r - 0.14, expand_r + 0.10, d_origin));
	cover = clamp(max(cover, smoothstep(0.75, 1.0, bloom)), 0.0, 1.0);

	float d_center = length((UV - vec2(0.5, 0.46)) * aspect_scale);
	float open_r = mix(-0.25, 1.55, release);
	float keep = smoothstep(open_r - 0.58, open_r + 0.08, d_center);
	float fade = 1.0 - smoothstep(0.45, 1.0, release);
	float release_rim = smoothstep(open_r - 0.45, open_r - 0.08, d_center)
		* (1.0 - smoothstep(open_r - 0.08, open_r + 0.16, d_center))
		* smoothstep(0.0, 0.12, release)
		* (1.0 - smoothstep(0.70, 1.0, release));

	float alpha = cover * keep * fade;
	vec3 outer_mist = vec3(0.08, 0.14, 0.19);
	vec3 core_mist = vec3(0.20, 0.34, 0.39);
	vec3 mint_rim = vec3(0.42, 0.78, 0.76);
	float center_soft = 1.0 - smoothstep(0.0, 1.15, d_center);
	vec3 base_col = mix(outer_mist, core_mist, center_soft * 0.85);
	float rim_glow = clamp(rim * 0.38 + release_rim * 0.36, 0.0, 0.52);
	vec3 col = mix(base_col, mint_rim, rim_glow);
	COLOR = vec4(col, clamp(alpha, 0.0, 1.0));
}
