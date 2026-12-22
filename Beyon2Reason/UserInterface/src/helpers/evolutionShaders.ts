/**
 * The GLSL (WebGL2, ES 3.00) of the evolution renderer. Strings only: the wiring is in components/evolution/EvolutionCanvas.vue.
 * Shared uniforms: uCam = (centre x, centre y, scale x, scale y); uPxToClip = clip units per device pixel; uZoom = device pixels per world unit;
 * uTime = seconds on the renderer's clock; uAnim = 1 when animation is on (0 freezes every wobble, sweep and pulse).
 */

const INV = `
/* 1 at high falling to 0 at low: smoothstep with its edges the right way round (GLSL leaves the other way undefined). */
float inv(float high, float low, float x) { return 1.0 - smoothstep(low, high, x); }`

const HSL = `${INV}
vec3 hsl2rgb(float h, float s, float l) {
  vec3 rgb = clamp(abs(mod(h * 6.0 + vec3(0.0, 4.0, 2.0), 6.0) - 3.0) - 1.0, 0.0, 1.0);
  return l + s * (rgb - 0.5) * (1.0 - abs(2.0 * l - 1.0));
}
float hash11(float n) { return fract(sin(n * 127.1) * 43758.5453); }
float hash21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }`

// ------------------------------------------------------------------------------------------------ dots
export const DOT_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in float aAngle;
in uint aMeta;
in uint aOrganism;
in vec2 aFx; // time of the last hit, time of appearing
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoom;
uniform float uRadii[12];
uniform uint uSelected;
uniform uint uHover;
uniform float uTime;
uniform float uAnim;
out vec2 vCorner;
flat out uint vMeta;
flat out float vSelected;
flat out float vHover;
flat out float vFlash;
flat out float vPhase;
out float vAngle;
void main() {
  uint type = aMeta & 31u;
  float selected = (aOrganism == uSelected) ? 1.0 : 0.0;
  float hover = (aOrganism == uHover) ? 1.0 : 0.0;
  float pop = 1.0;
  float flash = 0.0;
  if (uAnim > 0.5) {
    float age = max(uTime - aFx.y, 0.0) / 0.55;
    if (age < 1.0) {
      float u = age - 1.0;
      pop = 1.0 + 2.70158 * u * u * u + 1.70158 * u * u; // ease out with a little overshoot: a dot pops into being
    }
    flash = exp(-(uTime - aFx.x) * 7.0) * step(aFx.x, uTime);
  }
  float radiusPixels = max(uRadii[type] * uZoom, 1.5) * (1.0 + 0.35 * selected + 0.1 * hover) * pop;
  vec2 clip = (aPos - uCam.xy) * uCam.zw + aCorner * radiusPixels * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  vCorner = aCorner;
  vMeta = aMeta;
  vSelected = selected;
  vHover = hover;
  vFlash = flash;
  // The phase of every cycle (sweep, chomp, beat, flicker) must NOT come from the position: a moving dot would change its phase every
  // frame and the animation would race. It comes from the organism (stable); loose food has none, and drifts so slowly that its place will do.
  bool looseDot = ((aMeta >> 8) & 1u) == 1u;
  vPhase = looseDot ? fract(sin(dot(floor(aPos * 0.5), vec2(12.9898, 78.233))) * 43758.5453) : fract(sin(float(aOrganism % 1013u) * 12.9898) * 43758.5453);
  vAngle = aAngle;
}`

export const DOT_FRAG = `#version 300 es
precision highp float;
in vec2 vCorner;
flat in uint vMeta;
flat in float vSelected;
flat in float vHover;
flat in float vFlash;
flat in float vPhase;
in float vAngle;
uniform vec3 uTypeColors[12];
uniform vec3 uHighlight;
uniform float uTime;
uniform float uAnim;
out vec4 outColor;
const float TAU = 6.2831853;
${HSL}
void main() {
  float r = length(vCorner);
  float edge = max(fwidth(r) * 1.3, 0.02);
  float cover = 1.0 - smoothstep(1.0 - edge, 1.0, r);
  if (cover <= 0.0) discard;
  uint type = vMeta & 31u;
  float healthSteps = float((vMeta >> 5) & 7u);
  bool loose = ((vMeta >> 8) & 1u) == 1u;
  vec3 base = uTypeColors[type];
  float t = uTime * uAnim;
  float ph = vPhase * TAU;

  if (loose) {
    // loose food: a twinkling mote with a little four-point star
    float twinkle = 0.7 + 0.3 * sin(t * 3.0 + ph);
    float star = max(0.0, 1.0 - 9.0 * abs(vCorner.x) * abs(vCorner.y)) * (1.0 - r) * 0.7;
    vec3 food = base * (0.85 + 0.3 * twinkle) + vec3(star);
    outColor = vec4(food, (r > 0.8 ? 0.45 : 0.78) * cover * (0.75 + 0.25 * twinkle));
    return;
  }

  vec3 fill = base * (0.55 + 0.45 * healthSteps / 7.0);
  float c = cos(vAngle);
  float s = sin(vAngle);
  vec2 local = vec2(c * vCorner.x + s * vCorner.y, -s * vCorner.x + c * vCorner.y);
  float lr = length(local);
  vec3 color = fill;

  if (r > 0.66) {
    // the kind's ring
    float species = float((vMeta >> 16) & 65535u);
    vec3 ring = hsl2rgb(fract(species * 0.381966), 0.78, 0.52);
    float shimmer = 0.92 + 0.08 * sin(atan(vCorner.y, vCorner.x) * 3.0 + t * 2.0 + ph);
    color = ring * shimmer;
    color *= 1.0 - 0.45 * inv(0.05, 0.0, abs(r - 0.66)); // a dark line between ring and body
  } else {
    float notch = (local.x > 0.2 && abs(local.y) < 0.16) ? 1.0 : 0.0;
    if (type == 0u) { // core: a heartbeat glow and an eye
      float beat = 0.5 + 0.5 * sin(t * 3.2 + ph);
      color = mix(fill, vec3(1.0), inv(0.36, 0.08, lr) * (0.3 + 0.45 * beat));
      if (length(local - vec2(0.3, 0.0)) < 0.1) color = vec3(0.08);
    } else if (type == 1u) { // mouth: opens and closes
      float ang = atan(local.y, local.x);
      float open = 0.3 + 0.5 * (0.5 + 0.5 * sin(t * 5.0 + ph));
      if (local.x > 0.04 && abs(ang) < open && lr < 0.62) color = vec3(0.3, 0.02, 0.05);
      if (abs(abs(ang) - open) < 0.07 && lr > 0.3 && lr < 0.62) color = vec3(1.0);
    } else if (type == 2u) { // energy store: a glossy bead
      color = mix(fill, vec3(1.0, 0.95, 0.7), inv(0.42, 0.0, length(local - vec2(-0.14, -0.14))) * 0.55);
    } else if (type == 3u) { // brain: three nodes that flicker
      for (int k = 0; k < 3; k++) {
        float fk = float(k);
        vec2 node = 0.3 * vec2(cos(fk * 2.094 + 0.5), sin(fk * 2.094 + 0.5));
        float on = step(0.45, fract(sin(floor(t * 4.0) + fk * 7.0 + ph * 40.0) * 43758.5453));
        if (length(local - node) < 0.11) color = mix(fill * 0.6, vec3(1.0, 0.95, 1.0), on);
      }
    } else if (type == 4u) { // motor: spokes that turn
      float spoke = smoothstep(0.8, 0.95, abs(sin(atan(local.y, local.x) * 2.0 + t * 2.5)));
      color = mix(fill, fill * 1.7 + 0.1, spoke * 0.8 * step(lr, 0.6));
    } else if (type == 5u) { // radar: a sweeping beam
      float sweep = mod(t * 1.4 + ph, TAU);
      float d = mod(sweep - (atan(local.y, local.x) + 3.14159265), TAU);
      color += vec3(0.5, 1.0, 0.9) * exp(-d * 2.4) * 0.85;
      color = mix(color, vec3(1.0), inv(0.03, 0.0, abs(lr - 0.36)) * 0.5);
    } else if (type == 6u) { // touch: four feelers that blink
      vec2 q = abs(local);
      float blink = 0.5 + 0.5 * sin(t * 2.0 + ph);
      if (length(q - vec2(0.32, 0.0)) < 0.1 || length(q - vec2(0.0, 0.32)) < 0.1) color = mix(fill, vec3(1.0), 0.5 + 0.5 * blink);
    } else if (type == 7u) { // armour: plates
      color *= 1.0 - 0.4 * inv(0.06, 0.0, abs(lr - 0.36));
      color *= 1.0 - 0.3 * step(min(abs(local.x), abs(local.y)), 0.035);
    } else if (type == 8u) { // motion: a chevron that points the way
      float chevron = abs(local.y) - (0.45 - local.x) * 0.6;
      if (local.x > -0.3 && local.x < 0.45 && abs(chevron) < 0.08) color = vec3(1.0, 0.92, 0.7);
    } else if (type == 9u) { // leaf: veins, and it breathes
      float vein = step(abs(local.y), 0.04) * step(-0.5, local.x) + step(abs(abs(local.y) - (local.x + 0.5) * 0.5), 0.03) * step(local.x, 0.3) * step(-0.5, local.x);
      color = fill * (0.92 + 0.18 * sin(t * 1.5 + ph)) * (1.0 + 0.35 * vein);
    } else if (type == 10u) { // wood: grain
      color = fill * (0.88 + 0.12 * sin(local.y * 22.0 + local.x * 3.0));
    }
    if (notch > 0.5 && type != 1u && type != 8u) color *= 0.62;
  }

  // a little light from the upper left makes every dot a bead
  float z = sqrt(max(0.0, 1.0 - r * r));
  vec3 n = vec3(vCorner, z);
  vec3 L = normalize(vec3(-0.45, -0.55, 0.7));
  float diffuse = clamp(dot(n, L), 0.0, 1.0);
  float specular = pow(clamp(dot(reflect(-L, n), vec3(0.0, 0.0, 1.0)), 0.0, 1.0), 18.0) * 0.4;
  color = color * (0.74 + 0.46 * diffuse) + vec3(specular);

  color = mix(color, vec3(1.0), vFlash * 0.85);
  color += vec3(0.16) * vHover;
  if (vSelected > 0.5 && r > 0.84) {
    float dash = step(fract(atan(vCorner.y, vCorner.x) / TAU * 10.0 + t * 0.5), 0.62);
    color = mix(vec3(1.0), uHighlight, dash * (0.6 + 0.4 * sin(t * 6.0)));
  }
  outColor = vec4(color, cover);
}`

// ------------------------------------------------------------------------------------------------ halos under the cores
export const HALO_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
in uint aMeta;
in uint aOrganism;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoom;
uniform float uCoreRadius;
uniform uint uSelected;
uniform uint uHover;
uniform float uTime;
uniform float uAnim;
out vec2 vCorner;
out vec3 vColor;
flat out float vBoost;
${HSL}
void main() {
  uint type = aMeta & 31u;
  bool loose = ((aMeta >> 8) & 1u) == 1u;
  if (type != 0u || loose) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); return; } // only cores glow
  float phase = float(aOrganism % 997u) * 0.37;
  float breath = 1.0 + 0.12 * sin(uTime * uAnim * 1.3 + phase);
  float boost = 1.0 + ((aOrganism == uSelected) ? 0.9 : 0.0) + ((aOrganism == uHover) ? 0.5 : 0.0);
  float radiusPixels = uCoreRadius * uZoom * 3.6 * breath * (0.9 + 0.25 * boost);
  gl_Position = vec4((aPos - uCam.xy) * uCam.zw + aCorner * radiusPixels * uPxToClip, 0.0, 1.0);
  vCorner = aCorner;
  vBoost = boost;
  vColor = hsl2rgb(fract(float((aMeta >> 16) & 65535u) * 0.381966), 0.85, 0.55);
}`

export const HALO_FRAG = `#version 300 es
precision mediump float;
in vec2 vCorner;
in vec3 vColor;
flat in float vBoost;
uniform float uStrength;
out vec4 outColor;
void main() {
  float d = length(vCorner);
  if (d > 1.0) discard;
  float a = pow(1.0 - d, 2.6) * uStrength * vBoost;
  outColor = vec4(vColor, clamp(a, 0.0, 1.0));
}`

// ------------------------------------------------------------------------------------------------ bonds
export const BOND_VERT = `#version 300 es
in vec2 aCorner;   // x -1..1 along, y -1..1 across
in vec4 aSegment;  // ax, ay, bx, by (world)
in float aStretch;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoom;
out float vAcross;
out float vAlong;
out float vStretch;
void main() {
  float along = aCorner.x * 0.5 + 0.5;
  vec2 ca = (aSegment.xy - uCam.xy) * uCam.zw;
  vec2 cb = (aSegment.zw - uCam.xy) * uCam.zw;
  vec2 along2 = (cb - ca) / uPxToClip;
  float lengthPx = max(length(along2), 0.0001);
  vec2 perp = vec2(-along2.y, along2.x) / lengthPx;
  float widthPx = max(1.4, uZoom * 0.34);
  vec2 clip = mix(ca, cb, along) + perp * aCorner.y * widthPx * 0.5 * uPxToClip;
  gl_Position = vec4(clip, 0.0, 1.0);
  vAcross = aCorner.y;
  vAlong = along * length(aSegment.zw - aSegment.xy);
  vStretch = aStretch;
}`

export const BOND_FRAG = `#version 300 es
precision mediump float;
in float vAcross;
in float vAlong;
in float vStretch;
uniform vec3 uColor;
uniform float uTime;
uniform float uAnim;
out vec4 outColor;
void main() {
  float strain = clamp(vStretch * 2.2, 0.0, 1.0);
  vec3 color = mix(uColor, vec3(1.0, 0.28, 0.2), strain);
  float flow = 0.78 + 0.22 * sin(vAlong * 1.6 - uTime * uAnim * 5.0);
  float body = 1.0 - vAcross * vAcross;
  outColor = vec4(color, body * (0.55 + 0.4 * strain) * flow);
}`

// ------------------------------------------------------------------------------------------------ photons and light sources
export const PHOTON_VERT = `#version 300 es
in vec2 aPos;
uniform vec4 uCam;
uniform float uPointSize;
uniform float uTime;
uniform float uAnim;
out float vTwinkle;
void main() {
  gl_Position = vec4((aPos - uCam.xy) * uCam.zw, 0.0, 1.0);
  float h = fract(sin(float(gl_VertexID) * 12.9898) * 43758.5453);
  vTwinkle = 0.65 + 0.35 * sin(uTime * uAnim * 6.0 + h * 40.0);
  gl_PointSize = uPointSize * (0.8 + 0.5 * h) * (0.85 + 0.3 * vTwinkle);
}`

export const PHOTON_FRAG = `#version 300 es
precision mediump float;
in float vTwinkle;
uniform vec4 uColor;
out vec4 outColor;
void main() {
  float d = length(gl_PointCoord - 0.5) * 2.0;
  if (d > 1.0) discard;
  float a = pow(1.0 - d, 1.4);
  outColor = vec4(mix(uColor.rgb, vec3(1.0, 0.97, 0.85), (1.0 - d) * 0.6), uColor.a * a * vTwinkle);
}`

export const GLOW_VERT = `#version 300 es
in vec2 aCorner;
in vec2 aPos;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uRadiusPixels;
out vec2 vCorner;
void main() {
  gl_Position = vec4((aPos - uCam.xy) * uCam.zw + aCorner * uRadiusPixels * uPxToClip, 0.0, 1.0);
  vCorner = aCorner;
}`

export const GLOW_FRAG = `#version 300 es
precision highp float;
in vec2 vCorner;
uniform vec3 uColor;
uniform float uTime;
uniform float uAnim;
out vec4 outColor;
${INV}
void main() {
  float d = length(vCorner);
  if (d > 1.0) discard;
  float t = uTime * uAnim;
  float angle = atan(vCorner.y, vCorner.x);
  float rays = 0.55 + 0.45 * sin(angle * 7.0 + t * 0.8) * sin(angle * 11.0 - t * 1.1);
  float pulse = 0.2 + 0.025 * sin(t * 2.2);
  float core = inv(pulse + 0.1, pulse - 0.06, d);
  float halo = pow(1.0 - d, 2.2) * 0.5 * mix(1.0, rays, uAnim);
  float wave = fract(d * 2.2 - t * 0.35);
  float ripple = smoothstep(0.0, 0.07, wave) * inv(0.2, 0.07, wave) * (1.0 - d) * 0.35 * uAnim;
  outColor = vec4(mix(uColor, vec3(0.97, 0.55, 0.08), core), clamp(core + halo + ripple, 0.0, 1.0));
}`

// ------------------------------------------------------------------------------------------------ floor
export const FLOOR_VERT = `#version 300 es
in vec2 aCorner;
uniform vec4 uCam;
uniform vec2 uWorld;
out vec2 vWorld;
void main() {
  vWorld = aCorner * uWorld;
  gl_Position = vec4((vWorld - uCam.xy) * uCam.zw, 0.0, 1.0);
}`

export const FLOOR_FRAG = `#version 300 es
precision highp float;
in vec2 vWorld;
uniform vec3 uFloor;
uniform vec3 uAccent;
uniform vec2 uWorld;
uniform float uTime;
uniform float uAnim;
uniform float uDark;
out vec4 outColor;
${HSL}
float noise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x), mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x), f.y);
}
void main() {
  float t = uTime * uAnim;
  vec2 uv = vWorld / uWorld;
  float toEdge = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y));
  // slow drifting light, like looking down into water
  float n = noise(vWorld * 0.012 + vec2(t * 0.04, 0.0)) * 0.6 + noise(vWorld * 0.03 - vec2(0.0, t * 0.03)) * 0.4;
  vec3 color = uFloor * (1.0 + (uDark > 0.5 ? 0.4 : -0.035) * (n - 0.5));
  // drifting specks
  vec2 cell = floor(vWorld / 38.0);
  float h = hash21(cell);
  vec2 centre = (cell + 0.5 + 0.35 * vec2(sin(t * 0.2 + h * 30.0), cos(t * 0.17 + h * 20.0))) * 38.0;
  float speck = inv(2.4, 0.0, length(vWorld - centre)) * step(0.55, h) * (0.5 + 0.5 * sin(t * 0.9 + h * 40.0));
  color += (uDark > 0.5 ? vec3(0.45, 0.55, 0.8) : vec3(-0.22)) * speck * 0.4;
  // a soft shadow toward the edge and a line where the world ends
  color *= mix(uDark > 0.5 ? 0.82 : 0.93, 1.0, smoothstep(0.0, 0.2, toEdge));
  color = mix(color, uAccent, inv(0.004, 0.0, toEdge) * 0.55);
  outColor = vec4(color, 1.0);
}`

// ------------------------------------------------------------------------------------------------ particles
export const PARTICLE_VERT = `#version 300 es
in vec2 aCorner;
in vec4 aBody;   // x, y (world), size (world units), progress 0..1
in vec4 aColor;  // r, g, b, alpha
in float aKind;
uniform vec4 uCam;
uniform vec2 uPxToClip;
uniform float uZoom;
out vec2 vCorner;
out vec4 vColor;
out float vProgress;
flat out float vKind;
void main() {
  float sizePixels = max(aBody.z * uZoom, 2.5);
  gl_Position = vec4((aBody.xy - uCam.xy) * uCam.zw + aCorner * sizePixels * uPxToClip, 0.0, 1.0);
  vCorner = aCorner;
  vColor = aColor;
  vProgress = aBody.w;
  vKind = aKind;
}`

export const PARTICLE_FRAG = `#version 300 es
precision mediump float;
in vec2 vCorner;
in vec4 vColor;
in float vProgress;
flat in float vKind;
uniform float uDark;
out vec4 outColor;
${INV}
void main() {
  float r = length(vCorner);
  float alpha = 0.0;
  float bright = 1.0;
  if (vKind < 0.5) { // soft glow
    if (r > 1.0) discard;
    alpha = pow(1.0 - r, 2.0);
    bright = 1.0 + inv(0.4, 0.0, r) * 0.6;
  } else if (vKind < 1.5) { // ring, thinner as it grows
    float width = mix(0.22, 0.06, vProgress);
    alpha = smoothstep(1.0 - width * 2.0, 1.0 - width, r) * inv(1.0, 1.0 - width * 0.5, r);
  } else if (vKind < 2.5) { // shard: a diamond
    alpha = inv(1.0, 0.55, abs(vCorner.x) * 0.9 + abs(vCorner.y) * 2.2);
    bright = 1.3;
  } else { // plus
    alpha = max(inv(0.2, 0.05, abs(vCorner.x)) * (1.0 - abs(vCorner.y)), inv(0.2, 0.05, abs(vCorner.y)) * (1.0 - abs(vCorner.x)));
    alpha = max(alpha, 0.0);
  }
  if (alpha <= 0.002) discard;
  vec3 color = vColor.rgb * bright;
  if (uDark < 0.5) color *= 0.62; // on a light floor white and pale glows vanish: darken them
  outColor = vec4(color, vColor.a * alpha);
}`
