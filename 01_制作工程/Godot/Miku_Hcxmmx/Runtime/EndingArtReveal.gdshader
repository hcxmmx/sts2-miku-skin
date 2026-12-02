shader_type canvas_item;

uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform float scrim_alpha : hint_range(0.0, 1.0) = 0.34;
uniform float aspect = 1.7778;

void fragment() {
	float blur = (1.0 - smoothstep(0.0, 0.88, reveal)) * 0.011;
	vec3 col = texture(TEXTURE, UV).rgb;
	if (blur > 0.0002) {
		vec2 radius = vec2(blur / max(aspect, 0.5), blur);
		vec3 sum = col * 1.4;
		float weight = 1.4;
		for (int i = 0; i < 8; i++) {
			float angle = float(i) * 0.78539816339;
			vec2 offset = vec2(cos(angle), sin(angle)) * radius;
			sum += texture(TEXTURE, clamp(UV + offset, vec2(0.0), vec2(1.0))).rgb;
			weight += 1.0;
		}
		col = sum / weight;
	}

	float mist = (1.0 - smoothstep(0.0, 0.78, reveal)) * 0.34;
	col = mix(col, vec3(0.18, 0.30, 0.35), mist);

	float dist = length((UV - vec2(0.5, 0.46)) * vec2(1.0, 1.15));
	float vig = smoothstep(0.30, 1.02, dist);
	float scrim_ramp = mix(0.45, 1.0, smoothstep(0.0, 0.70, reveal));
	float dark = mix(scrim_alpha * 0.65, min(scrim_alpha + 0.22, 0.68), vig) * scrim_ramp;
	col = mix(col, vec3(0.04, 0.06, 0.12), dark);
	COLOR = vec4(col, 1.0);
}
