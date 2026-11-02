// Look variants of the creatures (ADR 0018): ArtGen tags the hair, the skin and the trousers of a doll in the alpha channel
// (254, 253, 252 of 255; invisible without this shader). One shared material per variant recolours the tagged pixels,
// keeping their shading: the hair is greyed by `hair_grey` and multiplied by `hair_tint`, the skin and the trousers are
// multiplied by their tints. Untagged pixels and the modulate (a hit flash, a faction tint) pass as they are.
shader_type canvas_item;

uniform vec3 hair_tint = vec3(1.0);
uniform float hair_grey = 0.0;
uniform vec3 skin_tint = vec3(1.0);
uniform vec3 pants_tint = vec3(1.0);

varying vec4 modulate;

void vertex() {
	modulate = COLOR;
}

void fragment() {
	vec4 c = texture(TEXTURE, UV);
	int tag = int(round(c.a * 255.0));
	vec3 rgb = c.rgb;
	if (tag == 254) {
		float luma = dot(rgb, vec3(0.299, 0.587, 0.114));
		rgb = mix(rgb, vec3(luma), hair_grey) * hair_tint;
		c.a = 1.0;
	} else if (tag == 253) {
		rgb *= skin_tint;
		c.a = 1.0;
	} else if (tag == 252) {
		rgb *= pants_tint;
		c.a = 1.0;
	}

	COLOR = vec4(clamp(rgb, 0.0, 1.0), c.a) * modulate;
}
