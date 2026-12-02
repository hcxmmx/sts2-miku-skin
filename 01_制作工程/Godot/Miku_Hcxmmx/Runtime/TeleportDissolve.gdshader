shader_type canvas_item;

uniform float progress = 0.0;
uniform float sprite_y = 0.0;
uniform vec4 atlas_rect = vec4(0.0, 0.0, 1.0, 1.0);
uniform float effect_time = 0.0;
varying float actor_y;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void vertex() {
	actor_y = VERTEX.y + sprite_y;
}

void fragment() {
	vec4 source = texture(TEXTURE, UV);
	vec2 local_uv = clamp((UV - atlas_rect.xy) / max(atlas_rect.zw, vec2(0.0001)), vec2(0.0), vec2(1.0));
	float jitter = (hash12(floor(local_uv * vec2(44.0, 76.0)) + floor(effect_time * 18.0)) - 0.5) * 34.0;
	// Sweep upward from feet (+20) to above hair (-455).
	float front_y = mix(25.0, -460.0, clamp(progress, 0.0, 1.0));
	float band = actor_y - front_y + jitter * clamp(progress * 3.0, 0.0, 1.0);
	float keep = 1.0 - smoothstep(-10.0, 16.0, band);
	float norm_band = band / 12.0;
	float rim = exp(-(norm_band * norm_band)) * smoothstep(0.0, 0.08, progress) * (1.0 - smoothstep(0.92, 1.0, progress));
	vec3 magic = mix(vec3(0.28, 0.94, 0.98), vec3(1.0, 0.90, 0.65), sin(effect_time * 6.0 + local_uv.x * 8.0) * 0.5 + 0.5);
	vec3 color = mix(source.rgb, magic * 1.4, clamp(rim * 0.92, 0.0, 1.0));
	color += vec3(0.85, 0.98, 1.0) * rim * 0.65;
	float out_alpha = source.a * max(keep, rim * 0.55);
	if (progress >= 0.995) {
		out_alpha = 0.0;
	}
	COLOR = vec4(color, out_alpha);
}
