# Techniques for a striking, cohesive look with no staff artist (Godot 4.7)

Rating scale used throughout: Payoff (visual impact), Art (how much hand-made art it needs), Diff (implementation difficulty for an AI-assisted coder). Each is Low / Med / High. Ratings are my synthesis from the cited sources, not measurements.

## 1. Which stylization techniques give the biggest visual payoff for the least hand-made art?

### Takeaway
The best ratio comes from a "constraint-first" stack: flat or vertex-colour low-poly geometry, a custom toon light ramp, depth/normal outlines and a strong lighting/fog/post pass. Tunic and Dredge both chose their styles *because* of limited art time or skill. Godot 4.x has ready, MIT/CC0 community shaders for toon ramps, outlines and Kuwahara, so most of these are copy-adapt-tune work, not research.

### Cited Findings
**Proof that constraints produce signature looks**
- Tunic: Andrew Shouldice deliberately used no textures, extremely low poly and a "cubist" look. Early prototypes were flat colour on low-poly geometry with lighting giving the depth. He said he chose constraints he could work within because his modelling skills were weak at the start — [Game Developer](https://www.gamedeveloper.com/road-to-igf-2023/how-tunic-weaves-wondrous-unknowable-worlds-inspired-by-inscrutable-nes-manuals); [Unity blog](https://blog.unity.com/games/smoke-mirrors-and-scrolling-textures-behind-the-scenes-of-tunic)
- Tunic's effects: gradient textures scrolled across UV-mapped tubes plus bloom, cheap and performant — [Unity blog](https://blog.unity.com/games/smoke-mirrors-and-scrolling-textures-behind-the-scenes-of-tunic)
- Dredge: the low-poly style was picked because of time limits. Painted 2D portraits pair with low-poly 3D environments, and hard edges run through the whole art direction — [Unity GDC resource](https://unity.com/resources/crafting-dredge-cozy-atmospheric-horror); [Game Developer, GCAP 2023](https://www.gamedeveloper.com/production/leveraging-the-unseen-to-turn-players-worst-fears-against-them-in-dredge); [80.lv creature design](https://80.lv/articles/tidal-terrors-designing-the-monsters-of-dredge/)

**Toon / cel shading with custom ramps** (Payoff High, Art Low, Diff Low)
- In Godot, defining `light()` in a spatial shader replaces the default shading, so you control all lighting. You can convert a StandardMaterial3D into a ShaderMaterial and then add `light()` — [Hexaquo tutorial](https://hexaquo.at/pages/understanding-godot-light-shaders-and-light-calculations-by-implementing-a-toon-light-shader/)
- A ready Godot 4.3 toon shader maps light amount onto a gradient-texture colour ramp — [godotshaders Toon Shader](https://godotshaders.com/shader/toon-shader/)
- "Flexible Toon Shader (Godot 4)" exposes band count, steepness, wrap and custom ramps. Known pitfall: the ramp input must be clamped (e.g. 0.01) or the darkest band picks the wrong colour — [godotshaders](https://godotshaders.com/shader/flexible-toon-shader-godot-4/)
- The built-in `diffuse_toon` render mode is a simpler option when you don't need custom ramps. A 2D canvas_item variant samples a gradient by N·L — [search summary of godotshaders pages](https://godotshaders.com/shader/2d-cell-toon-style-shader/)

**Outlines (depth/normal edge detection)** (Payoff High, Art None, Diff Low–Med)
- "3D Pixel art outline & highlight" shader for Godot 4 works as a post-process or per-object shader and uses depth and normal differences. A perspective-camera adaptation also exists — [godotshaders](https://godotshaders.com/?p=4754); [perspective version](https://godotshaders.com/shader/3d-pixel-art-outline-highlight-shader-perspective-camera/)
- A free PixelageGames demo (Godot 4.4.1) ships a post-process shader that draws outer and inner edges on 3D meshes, with a video tutorial — [itch.io](https://pixelagegames.itch.io/godot-3d-pixelart-demo)

**Painterly / Kuwahara post-processing** (Payoff Med–High, Art None, Diff Med)
- MIT-licensed Godot 4 port of Acerola's Generalized Kuwahara exists. Commenters report trouble running it on a 3D scene rendered through a SubViewport — [godotshaders Generalized Kuwahara](https://godotshaders.com/shader/generalized-kuwahara/)
- Anisotropic Kuwahara port with kernel-size parameter — [godotshaders](https://godotshaders.com/?p=8988)
- Older CC0 Kuwahara asset (Godot 3.4) notes larger kernels run more slowly — [Godot asset library](https://godotassetlibrary.com/asset/ECSeMJ/kuwahara-shader)
- Background on edge-preserving painterly filters — [Maxime Heckel](https://blog.maximeheckel.com/posts/on-crafting-painterly-shaders)

**Pixelated 3D ("t3ssel8r style")** (Payoff Very High, Art Low, Diff High)
- Godot 4.7 added nearest-neighbour scaling for 3D viewport resolution scaling, at roughly the same cost as bilinear (2D unaffected). This makes "render 3D at low res, upscale crisply" a built-in setting — [Godot 4.7 release page](https://godotengine.org/releases/4.7/)
- The hard part is stability. Forum threads say camera snapping that locks pixels is itself what causes jitter, perspective cameras break pixel-perfection because distant objects scale by non-integer amounts, and there's no open-source Godot example of a smooth, creep-free 3D pixel-art camera — [Godot forum 4.4](https://forum.godotengine.org/t/pixellated-3d-smooth-camera-prevent-jitter/116363); [Godot forum 4.7](https://forum.godotengine.org/t/pixel-art-sprite-jitters-while-moving-in-a-2d-gameplay-in-a-3d-world-2-5d-setup-godot-4-7/145750); [godotforums](https://godotforums.org/d/36180-subpixel-snapping-in-a-3d-pixel-art-game)
- A March 2026 arXiv paper ("texel splatting") argues camera snapping only handles uniform shifts, and proposes snapping the rendering probe origin to a world grid instead. It is research, not a Godot tool — [arXiv 2603.14587](https://arxiv.org/html/2603.14587v1)
- I found no verified primary write-up of t3ssel8r's own method.

**Vertex-colour low-poly + strong lighting / fog** (Payoff High, Art Low, Diff Low)
- Supported by the Tunic and Dredge findings above. Volumetric fog and fog volumes exist but only on Forward+ (see Q4).

**Scrolling gradient textures, bloom, stylized particles** (Payoff Med–High, Art Low, Diff Low)
- Tunic's light effects (see above). Godot 4.7 lets you tweak 3D particle scale and rotation, and adds conic `GradientTexture2D` fills for fake-3D shading — [Godot 4.7 release page](https://godotengine.org/releases/4.7/)

### Inferences
- Recommended "cheapest signature" stack: low-poly flat or vertex-coloured meshes + ramp toon `light()` + one depth/normal outline post-process + fixed limited palette + fog/bloom. All four have working Godot 4 starting points, so it's mostly tuning work for an AI-assisted coder.
- Pixelated 3D has the biggest wow factor but the highest risk: Godot 4.7's nearest-neighbour scaling solves upscaling, but camera stability needs custom work (orthographic camera, snap camera to texel grid, offset the final blit by the sub-pixel remainder). That's a known community recipe, but I couldn't find an authoritative Godot source for it, so treat it as unverified.
- Kuwahara is a single post-pass that hides crude geometry and textures, so it pairs well with "no artist". Cost scales with kernel size, so it needs a quality setting.
- Dithering and palette quantization (palette LUT as the last post-pass) is cheap and very cohesive. I didn't fetch a specific Godot source for it this round. It's a standard full-screen shader pattern.
- SDF/raymarched shapes: high payoff for abstract or "magical" looks but hard to integrate with gameplay, lighting and collision. Low priority for a small team.

### Gaps
- No primary-source breakdown of t3ssel8r's pipeline, and no published Godot reference implementation of a jitter-free 3D pixel-art camera.
- No measured GPU costs for Kuwahara, outlines or toon shaders in Godot.
- No dedicated Godot source gathered on dithering/palette quantization or SDF raymarching.

## 2. 3D-to-2D pipelines and procedural animation instead of hand animation

### Takeaway
Rendering animated 3D models into low-res sprites is a proven commercial pipeline (Dead Cells) that trades drawing every frame for modelling and rigging once. Godot 4.4–4.6 now ships a full set of 3D skeleton modifiers (IK, look-at, spring bones), so procedural animation in 3D is now built into the engine. 2D cutout animation is still best served by Spine (cheap one-time licence, official Godot runtime) or Godot's Skeleton2D.

### Cited Findings
**3D rendered to sprites** (Payoff High, Art Med — models and rigs, no frame drawing — Diff Med)
- Dead Cells built characters in 3D, animated them, then rendered every frame into low-resolution sprites. The artist said they needed pixel art without hand-drawing every retake — [80.lv case study](https://80.lv/articles/case-study-dead-cells-character-art-pipeline); [Game Developer deep dive (title/quote via search)](https://gamedeveloper.com/program/gama-archive)
- The same pipeline makes normal maps easy, so sprites can be lit dynamically — [spritec README](https://docs.rs/crate/spritec/0.1.0/source/README.md)
- Tools and recreations: "Blender to Pixels" tool, and a Devpost recreation with Blender + Godot + VRoid — [itch.io astropulse](https://astropulse.itch.io/blender-to-pixels); [Devpost](https://devpost.com/software/the-dead-cells-animation-pipeline)

**Procedural animation in 3D: Godot built-ins** (Payoff High, Art Low, Diff Med)
- 4.4: `SkeletonModifier3D` base, `LookAtModifier3D`, `RetargetModifier3D`. 4.5: `SpringBoneSimulator3D` (jiggle and secondary motion), `BoneConstraint3D`, `AimModifier3D`, copy/convert transform modifiers. 4.6: `IKModifier3D` family with `TwoBoneIK3D`, `ChainIK3D`, `SplineIK3D`, `FABRIK3D`, `CCDIK3D`, `JacobianIK3D`, plus `LimitAngularVelocityModifier3D`. That's 19 new modifiers in total. `TwoBoneIK3D` and `SplineIK3D` are always deterministic. The article covers 3D only, not 2D — [Godot blog "IK returns in 4.6"](https://godotengine.org/article/inverse-kinematics-returns-to-godot-4-6/)
- 80.lv covered an IK-driven procedural spider locomotion system in Godot 4.5 — [80.lv](https://80.lv/articles/ik-driven-procedural-spider-locomotion-in-godot-4-5)
- Rain World-style approach: legs raycast for surfaces, with IK and angle constraints — [Univ. of Tartu course project](https://courses.cs.ut.ee/2025/cg/fall/Main/Project-ProceduralAnimation)
- Spring-driven pelvis height + FABRIK legs for a skateboarder (game jam) — [itch.io devlog](https://upakai.itch.io/grail/devlog/734501/how-the-procedural-animation-of-the-skateboarder-works)
- Soft-body (mass-spring) procedural animation and squash-and-stretch in Godot (master's thesis) — [Kintzel MA](https://chaotic-pan.github.io/MA.html)

**2D cutout / skeletal** (Payoff Med, Art Med — you still need painted body parts — Diff Low–Med)
- Spine: one-time licences, Essential about $69 and Professional about $369–379 (sources differ). Essential lacks meshes and advanced features. Both are valid for runtimes below $500k annual revenue, and the official runtime list includes Godot — [Esoteric purchase page](https://esotericsoftware.com/spine-purchase); [Spine forum staff](https://fr.esotericsoftware.com/forum/d/26942-spine-license-for-runtime-integration-in-practice-unclarity)
- 2D procedural walk on uneven terrain in Godot 4 using the "Souperior 2D" skeleton modifications addon — [itch.io demo](https://moynilr.itch.io/2d-procedural-ik-walk-demo)

### Inferences
- For a team with no artist, 3D → low-res sprite (or live pixelated 3D, see Q1) beats hand-drawn sprites: one rigged model gives every angle and every animation, and IK/springs add life without keyframing.
- Deterministic-tick projects (like this one, 10 Hz fixed-point core) should keep procedural animation purely in the presentation layer. Godot's note that `TwoBoneIK3D`/`SplineIK3D` are deterministic helps with replay consistency, but the visuals don't need to be in Core anyway.
- Squash/stretch, hit-flash, springs on scale, and procedural bobbing are pure code and give "juice" for zero art.

### Gaps
- No primary-source text from the Dead Cells Gamasutra article was retrieved, only the title and quote via secondary sources.
- No confirmation of the state of 2D IK (Skeleton2D modifications) in Godot 4.7. The 4.6 IK article is 3D-only.
- DragonBones status in Godot 4 wasn't checked.

## 3. What can be generated procedurally well, and what still needs an artist? What does a small amount of commissioned art cost in 2025–2026?

### Takeaway
Procedural generation works well for structure and repetition (terrain, buildings from modular tiles, vegetation, FX, noise textures, sound effects). Faces, portraits, key characters, logos and key art still benefit most from a human. Dredge's model (a few painted 2D portraits on top of simple 3D) shows how a small art budget can be spent where players look closest. Indie freelance prices are roughly $60–150 per coloured character concept, about $250+ per character sheet, and $2–20 per pixel-art animation frame depending on size.

### Cited Findings
**Procedural strengths**
- Oskar Stålberg (Bad North, Townscaper) used Wave Function Collapse to assemble dioramas and towns from small handcrafted tilesets — the pieces are hand-made, the arrangement is procedural — [Game Developer: How Townscaper works](https://www.gamedeveloper.com/game-platforms/how-townscaper-works-a-story-four-games-in-the-making); [80.lv WFC dioramas](https://80.lv/articles/using-wave-function-collapse-algorithm-for-dioramas)
- WFC reference implementation — [mxgmn/WaveFunctionCollapse](https://raw.githubusercontent.com/mxgmn/WaveFunctionCollapse/master/README.md)
- Godot 4.7 adds `DrawableTexture2D` (draw directly into textures at runtime, replacing Viewport hacks), CSG autosmooth, and a 2D Scene Paint mode for scattering decorations — [Godot 4.7 release page](https://godotengine.org/releases/4.7/)

**Where a human artist matters (by example)**
- Dredge pairs painted 2D character portraits (influenced by Disco Elysium and Dishonored) with low-poly environments — [Tacoma Ledger via search](https://thetacomaledger.com/?p=67602); [Unity GDC resource](https://unity.com/resources/crafting-dredge-cozy-atmospheric-horror)

**Freelance prices (asking prices from listings, not surveys)**
- Studio guide (RocketBrush, 2025): character sketch $200–600, coloured concept $300–1,500, ~$35–37/h. Two of their pages disagree, and it's a vendor, so likely high — [RocketBrush character concept cost](https://rocketbrush.com/blog/character-concept-art-cost-a-full-guide); [RocketBrush handbook](https://rocketbrush.com/blog/concept-art-pricing-a-handbook-for-studios)
- Individual freelancer: sketch $15, full body $100, character sheet $250 (front rendered + flat back) — [lumencircle](https://lumencircle.carrd.co/)
- Fiverr: $30 line-art concept, $60 full colour cel-shaded — [Fiverr listing](https://fiverr.com/daliennek/do-character-art-dnd-and-game-art)
- Pixel animation per frame: 16×16 ≈ $2, 32×32 ≈ $3, 48×48 ≈ $5, 64×64 ≈ $8–15, 128×128 ≈ $20. Some artists charge base + per-frame (e.g. $60 + $15/frame at 64×64). A 2023 form charged $10 per frame unshaded and $20 shaded — [Aseprite community pricing thread](https://community.aseprite.org/t/a-simple-pricing-sanity-check-for-pixel-art-commissions/28697); [jamesfoxbr prices](https://sites.google.com/view/jamesfoxbr/prices/pixel-art); [GLWuffie form](https://form.jotform.com/223061084472046)
- Lead time: a character sheet can take 3–8 weeks from some sellers — [Fiverr listing](https://fiverr.com/artomica/do-character-design-sheets)

### Inferences
- Rough budget for "a small amount of art": 3 hero character sheets (~$750–1,500 mid-tier freelance), 1 key art/capsule illustration (no reliable number found, likely several hundred dollars and up), portraits for NPCs at ~$100–150 each. That's about $1.5–3k for the human touch, with everything else procedural or shader-driven.
- Consistency recipe: commission a style sheet first (palette, line weight, lighting direction, 1 reference character), hand it to every later artist, and impose a palette LUT and outline shader in-engine so even mismatched inputs converge.
- Procedural sound (sfxr/jsfxr-style generators) and procedural music are well-known options, but I didn't gather sources for them this round.
- Check commercial-use licence terms in every Fiverr/marketplace offer. Several listings note pricing depends on licensing.

### Gaps
- No reliable 2025–2026 survey of key-art/capsule-art prices (Steam capsule) was found.
- No authoritative ArtStation/Upwork rate survey; all numbers are marketplace asking prices.
- Procedural creatures and procedural audio weren't covered with sources.
- Townscaper's irregular grid wasn't confirmed by the sources retrieved.

## 4. What Godot 4.3–4.7 supports out of the box, and known performance pitfalls

### Takeaway
Godot 4.3+ has the Compositor (custom compute post-effects), 4.4–4.6 added the skeleton modifier/IK stack, 4.5 added stencil buffer and a shader baker, and 4.7 added nearest-neighbour 3D scaling, AreaLight3D, HDR output, DrawableTexture2D and inline shader previews. The main pitfalls: SDFGI and volumetric fog are Forward+-only and expensive, the Compositor isn't available on Compatibility, shader compilation needs ubershaders/baker, and 2D lights get costly with size and count.

### Cited Findings
**Compositor / custom post-processing**
- `CompositorEffect` (tool script) attaches to a WorldEnvironment or Camera3D and runs a GLSL compute shader at a chosen callback (e.g. `POST_TRANSPARENT`, after transparents and before built-in post effects). Supported only on Mobile and Forward+. Callbacks run on the rendering thread — [Godot docs: The Compositor (4.4)](https://docs.godotengine.org/en/4.4/tutorials/rendering/compositor.html); [4.3 docs](https://docs.godotengine.org/en/4.3/tutorials/rendering/compositor.html)

**4.5**
- Stencil buffer support (headline feature) and the shader baker, which precompiles shaders at export to cut startup time. Ubershaders handle in-game stutter by precompiling one pipeline and compiling optimised variants in the background — [Godot 4.5 release page](https://godotengine.org/releases/4.5/); [Docs: reducing pipeline-compilation stutter (4.7)](https://docs.godotengine.org/en/4.7/tutorials/performance/pipeline_compilations.html)
- The pipeline precompilation docs apply to Forward+ and Mobile only, not Compatibility, and some cases still aren't covered — [same docs](https://docs.godotengine.org/en/4.5/tutorials/performance/pipeline_compilations.html)

**4.7 (released mid-2026)**
- AreaLight3D (rectangular area lights, softer shadows), HDR output (Windows, macOS, iOS, visionOS, Linux Wayland; not Compatibility, Web or Android), clearcoat overhaul, per-pass environment uniform buffers (faster), nearest-neighbour 3D resolution scaling, 3D particle scale/rotation, CSG autosmooth, DrawableTexture2D, conic gradients, inline shader previews in the editor, 2D Scene Paint mode — [Godot 4.7 release page](https://godotengine.org/releases/4.7/); [Phoronix](https://phoronix.com/news/godot-4.7-released); [Digital Production](https://digitalproduction.com/2026/06/23/godot-4-7-turns-up-hdr/)

**SDFGI and volumetric fog**
- Neither is available in the Mobile or Compatibility renderers, only Forward+ — [Godot docs: internal rendering architecture](https://docs.godotengine.org/en/4.6/engine_details/architecture/internal_rendering_architecture.html); [SDFGI docs](https://docs.godotengine.org/en/4.8/tutorials/3d/global_illumination/using_sdfgi.html)
- SDFGI is one of the most demanding GI techniques. Older dedicated GPUs and integrated graphics need tuning (cascade count, occlusion off, larger min cell size) — [SDFGI docs](https://docs.godotengine.org/en/4.8/tutorials/3d/global_illumination/using_sdfgi.html)
- Anecdote: an integrated-GPU user keeps SDFGI and volumetric fog off while iterating — [Godot forum](https://forum.godotengine.org/t/using-the-mobile-renderer-for-editing-and-forward-for-the-final-game/146142)
- Mobile renderer with HDR 2D uses RGBA16F, increasing bandwidth — [rendering architecture docs](https://docs.godotengine.org/en/4.6/engine_details/architecture/internal_rendering_architecture.html)

**2D lights**
- Bigger 2D lights cost more (more pixels touched). Light height only matters with normal maps. Shadows need hand-matched `LightOccluder2D` polygons. Off-screen occluder culling helps — [Godot docs: 2D lights and shadows](https://docs.godotengine.org/en/4.4/tutorials/2d/2d_lights_and_shadows.html)
- Forum advice: if you don't need normal mapping or shadows, use additive sprites instead of PointLight2D. Another post mentions a 16-light limit that's easy to hit on tilemaps (unverified) — [Godot forum](https://forum.godotengine.org/t/pointlight2d-performance-and-optimization/137342); [Godot forum dark game](https://forum.godotengine.org/t/working-around-godots-2d-light-limitations-for-a-dark-game/81311)

### Inferences
- For a stylized game that needs to run on modest PCs, don't rely on SDFGI. A toon ramp + baked or simple directional light + fake fog (depth-based fog in the post pass or the cheap non-volumetric depth fog) gives the look at a fraction of the cost and also works in Mobile.
- Do post effects (outline, palette quantization, Kuwahara) either as a full-screen quad spatial shader or as a CompositorEffect. The quad is simpler, the Compositor is cleaner and more flexible but Forward+/Mobile only.
- Enable the shader baker for exports and keep the number of unique materials small (one shared toon material with per-instance parameters). That also helps visual consistency.
- For this project specifically (C# Core + Godot view, `tools/bench-render.sh` exists): any of these techniques stays entirely in `src/Game` and doesn't touch Core determinism.

### Gaps
- No concrete frame-time numbers for volumetric fog, SDFGI, Compositor effects or 2D lights on reference hardware.
- Stencil-buffer use cases (e.g. outlines via stencil, see-through silhouettes) weren't researched in depth.
- 4.3 and 4.4 release highlights weren't fetched individually (beyond Compositor and skeleton modifiers).
