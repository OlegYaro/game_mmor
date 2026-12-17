// Shared by fog.gdshader and mist.gdshader (ADR 0010, ADR 0016): which map tile covers a world pixel.
// fog_mask: one texel per tile, R = fog state (0 unknown, 128 explored, 255 visible), G = visual height step (0..3).
// The includer declares: uniform sampler2D fog_mask, uniform int map_size, uniform vec3 geometry (tile width, tile height,
// height step in pixels; FogOverlay sets them from IsoProjection).

// Ground tile under a world point (IsoProjection.TileAtSubPixel): centre px = hw(x - y) + hw, py = hh(x + y) + hh.
ivec2 tile_at(vec2 p) {
	float hw = geometry.x * 0.5;
	float hh = geometry.y * 0.5;
	float u = p.x - hw;
	float v = p.y - hh;
	return ivec2(floor(vec2(u + 2.0 * v + hw, 2.0 * v - u + hw) / geometry.x));
}

// The mask of the front-most block covering a world pixel, as in IsoProjection.PickTile: candidates are the ground picks of
// the pixel moved down by k steps (k = 3..0); the first whose height is at least k wins. False when no tile of the map covers it.
bool front_mask(vec2 p, out vec2 mask) {
	for (int k = 3; k >= 0; k--) {
		ivec2 t = tile_at(p + vec2(0.0, geometry.z * float(k)));
		if (t.x < 0 || t.y < 0 || t.x >= map_size || t.y >= map_size) {
			continue;
		}
		vec2 m = texelFetch(fog_mask, t, 0).rg;
		if (m.g * 255.0 + 0.5 >= float(k)) {
			mask = m;
			return true;
		}
	}
	mask = vec2(0.0);
	return false;
}

// A three-octave noise sum (0..1) for the cloud shade and the mist banks, read from a tileable 256 px texture that Atmosphere
// builds once (Atmosphere.Noise): one texture read per pixel instead of twelve hashes. `p` is in base noise cells; the texture
// spans eight of them.
uniform sampler2D noise_tex : repeat_enable, filter_linear;

float fbm3(vec2 p) {
	return texture(noise_tex, p / 8.0).r;
}
