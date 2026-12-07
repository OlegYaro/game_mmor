// Material marks of the buildings (step 3a, VIS-10): ArtGen tags the opaque pixels of a building frame by what they are made of in the
// alpha channel (247 timber, 248 stone, 249 roof, 250 doors and shutters of 255; 251..254 are the dolls' tags, see creature.gdshader).
// One shared material per era look multiplies the tagged pixels by that look's tints, keeping their shading; untagged pixels and the
// modulate (a ghost's tint, a hit flash) pass as they are. A frame without marks is drawn as it was. A plain sprite shows the marks
// as 97 % opaque, which nobody sees.
shader_type canvas_item;

uniform vec3 wood_tint = vec3(1.0);
uniform vec3 stone_tint = vec3(1.0);
uniform vec3 roof_tint = vec3(1.0);
uniform vec3 door_tint = vec3(1.0);

varying vec4 modulate;

void vertex() {
	modulate = COLOR;
}

void fragment() {
	vec4 c = texture(TEXTURE, UV);
	int tag = int(round(c.a * 255.0));
	vec3 rgb = c.rgb;
	if (tag == 247) {
		rgb *= wood_tint;
		c.a = 1.0;
	} else if (tag == 248) {
		rgb *= stone_tint;
		c.a = 1.0;
	} else if (tag == 249) {
		rgb *= roof_tint;
		c.a = 1.0;
	} else if (tag == 250) {
		rgb *= door_tint;
		c.a = 1.0;
	}

	COLOR = vec4(clamp(rgb, 0.0, 1.0), c.a) * modulate;
}
