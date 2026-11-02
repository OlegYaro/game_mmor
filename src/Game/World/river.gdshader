// The river ribbon's water (ADR 0016), on every RiverLayer. RiverLayer marks its strokes by alpha: 253/255 water (shallow
// edge and deep middle), 254/255 foam on the edge of the water; anything else (banks, the flow dashes) passes through.
// Water gets sun glints: short world-space dashes drifting along x and twinkling; foam is broken up by drifting noise
// (a broken pixel shows the bank under it). Everything snaps to whole world pixels.
shader_type canvas_item;

uniform float enabled = 0.0;
uniform vec3 glint_color = vec3(0.91, 0.96, 1.0);
uniform float glint_density = 0.06;
uniform float glint_speed = 14.0;
uniform float foam_density = 0.55;

varying vec2 world;

const float WATER_TAG = 253.0 / 255.0;
const float FOAM_TAG = 254.0 / 255.0;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
	vec4 c = COLOR;
	if (enabled > 0.5 && abs(c.a - FOAM_TAG) < 0.002) {
		vec2 p = floor(world);
		float n = hash12(floor((p + vec2(TIME * 3.0, 0.0)) / vec2(3.0, 1.0)));
		if (n > foam_density) {
			discard;
		}
		c.a = 1.0;
	} else if (abs(c.a - WATER_TAG) < 0.002) {
		c.a = 1.0;
		if (enabled > 0.5) {
			vec2 p = floor(world);
			vec2 dash = floor(vec2((p.x + floor(TIME * glint_speed)) / 3.0, p.y));
			float twinkle = floor(TIME * 1.3 + hash12(dash) * 7.0);
			if (hash12(dash + twinkle * 0.37) > 1.0 - glint_density) {
				c.rgb = glint_color;
			}
		}
	}
	COLOR = c;
}
