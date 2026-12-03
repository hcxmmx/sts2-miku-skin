shader_type canvas_item;

uniform vec4 ghost_color : source_color = vec4(0.224, 0.773, 0.733, 1.0);
uniform float outline_alpha = 0.75;
uniform float fill_alpha = 0.16;
varying vec4 v_modulate;

void vertex() {
	v_modulate = COLOR;
}

void fragment() {
	float a = texture(TEXTURE, UV).a;
	vec2 px = TEXTURE_PIXEL_SIZE * 4.5;

	float n1 = texture(TEXTURE, UV + vec2(px.x, 0.0)).a;
	float n2 = texture(TEXTURE, UV - vec2(px.x, 0.0)).a;
	float n3 = texture(TEXTURE, UV + vec2(0.0, px.y)).a;
	float n4 = texture(TEXTURE, UV - vec2(0.0, px.y)).a;
	vec2 d = px * 0.707;
	float n5 = texture(TEXTURE, UV + d).a;
	float n6 = texture(TEXTURE, UV - d).a;
	float n7 = texture(TEXTURE, UV + vec2(d.x, -d.y)).a;
	float n8 = texture(TEXTURE, UV + vec2(-d.x, d.y)).a;

	float nmax = max(max(max(n1, n2), max(n3, n4)), max(max(n5, n6), max(n7, n8)));
	float nmin = min(min(min(n1, n2), min(n3, n4)), min(min(n5, n6), min(n7, n8)));

	float outer = clamp(nmax - a, 0.0, 1.0);
	float inner = clamp(a - nmin, 0.0, 1.0);
	float outline = clamp(outer + inner * 0.75, 0.0, 1.0);

	float scan = 0.65 + 0.35 * sin(UV.y * 110.0 - TIME * 2.5);
	vec3 col = mix(ghost_color.rgb, vec3(0.86, 1.0, 0.98), outline * 0.45);
	float alpha = clamp(outline * outline_alpha + a * fill_alpha * scan, 0.0, 1.0);
	COLOR = vec4(col * v_modulate.rgb, alpha * v_modulate.a);
}
