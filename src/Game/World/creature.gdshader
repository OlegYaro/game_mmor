// Look variants of the creatures (ADR 0018): ArtGen tags the hair, the skin and the trousers of a doll in the alpha channel
// (254, 253, 252 of 255; invisible without this shader). One shared material per variant recolours the tagged pixels,
// keeping their shading: the hair is greyed by `hair_grey` and multiplied by `hair_tint`, the skin and the trousers are
// multiplied by their tints. Untagged pixels and the modulate (a hit flash, a faction tint) pass as they are.
// Iteration 2 (Б3, 03_combat_design §2.5): a fighter's material may draw a 1 px outline of its side's colour round the doll
// (`outline_color`, its alpha 0: none) while `outline_on` is 1 — the combat layer turns it on from a zoom of 2.
// Q18 (VIS-20): the tunic is tagged 251; while `tunic_on` is 1 it takes the squad's `tunic_color`, shaded by the drawn
// pixel's luma (the same formula as SquadColors.ShadeOf), so the doll keeps its light and shade in any colour.
shader_type canvas_item;

uniform vec3 hair_tint = vec3(1.0);
uniform float hair_grey = 0.0;
uniform vec3 skin_tint = vec3(1.0);
uniform vec3 pants_tint = vec3(1.0);
uniform vec4 outline_color = vec4(0.0);
uniform float outline_on = 0.0;
uniform vec3 tunic_color = vec3(1.0);
uniform float tunic_on = 0.0;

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
	} else if (tag == 251) {
		if (tunic_on > 0.5) {
			float luma = dot(rgb, vec3(0.299, 0.587, 0.114));
			rgb = tunic_color * clamp(0.3 + 1.9 * luma, 0.3, 1.3);
		}
		c.a = 1.0;
	}

	vec4 result = vec4(clamp(rgb, 0.0, 1.0), c.a) * modulate;
	if (outline_on > 0.5 && outline_color.a > 0.0 && c.a <= 0.5) {
		vec2 px = TEXTURE_PIXEL_SIZE;
		float near = max(max(texture(TEXTURE, UV + vec2(px.x, 0.0)).a, texture(TEXTURE, UV - vec2(px.x, 0.0)).a),
				max(texture(TEXTURE, UV + vec2(0.0, px.y)).a, texture(TEXTURE, UV - vec2(0.0, px.y)).a));
		if (near > 0.5) {
			result = vec4(outline_color.rgb, outline_color.a * modulate.a);
		}
	}

	COLOR = result;
}
