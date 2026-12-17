# Game feel and UX in 2025–2026: what reads as modern versus dated (controls, combat, camera, UI, onboarding)

Note on sources: much "game feel" knowledge lives in talks, devlogs and forum posts rather than peer-reviewed work. Where a number is a community rule of thumb, it is marked as such. Research date: Dec 2026.

## 1. Which game-feel techniques are now standard, and which recent games set the bar (2023–2026)?

### Takeaway
"Forgiveness" input tricks (coyote time, input buffering, corner correction) and layered feedback on impact (hit-stop, a little shake, particles, sound, number pop) are now baseline expectations, not extras. The current benchmarks players and critics name are Celeste (the reference for forgiveness), Hollow Knight: Silksong (2025, tight controls), Astro Bot (2024, haptics and feel), Balatro (2024, juice in a non-action game), and Hades II (2025, combat loop).

### Cited Findings
- Celeste's published list of hidden forgiveness mechanics: coyote time (jump shortly after leaving a ledge); jump buffering (a jump pressed slightly before landing fires on the landing frame); half gravity at the jump peak while jump is held; jump corner correction (head-bonk on a corner nudges you around it); dash corner correction and semi-solid popping (a dash that clips a ledge pops you up onto it); lift momentum stored for "a few frames"; wall jump allowed from 2 px away (about a quarter tile at 320x180); super wall jump from about 5 px; stamina refund grace window. Thorson says the team did not invent these but they are core to moment-to-moment feel. — [Maddy Thorson, "Celeste & Forgiveness"](https://maddymakesgames.com/articles/celeste_and_forgiveness/index.html)
- Celeste's coyote window is often quoted as 5 frames (community wiki, not the developer); the official article gives no frame counts. — [GameSpot](https://www.gamespot.com/articles/celeste-dev-explains-how-they-made-their-game-feel/1100-6474775/); [DGMI wiki: Coyote Time](https://dgmiwiki.wpi.edu/mechanic/coyote_time)
- Input buffering generalises beyond jumps: attacks, dodges and even menu navigation. The failure it fixes is "I pressed on time and the input vanished because the game state wasn't ready." — [gamedev.net](https://gamedev.net/news/4298-your-players-hate-missed-jump-inputs-heres-why/); [Tooster devlog](https://tooster.itch.io/chapter-01/devlog/560384/input-buffering-coyote-time)
- Action cancelling (interrupting an attack into a dodge) is riskier than buffering because it opens more exploits; design it deliberately. — [Medium: Input Buffering, Action Canceling](https://medium.com/@yosispring/input-buffering-action-canceling-and-also-forbidden-knowledge-47a3f8a95151)
- Hit-stop rule-of-thumb durations (community guide, not authoritative): light hits 30–50 ms, heavy 60–100 ms, crits 100–150 ms; even 2–3 frames of freeze increase perceived impact. Tuning advice: test at double and half values and bisect; faster games want tighter windows. — [kindatechnical guide](https://kindatechnical.com/game-development/input-buffering-coyote-time-and-game-feel.html); [bugnet.io](https://bugnet.io/blog/coyote-time-and-input-buffering-explained)
- "Juice It or Lose It" (Martin Jonasson and Petri Purho, GDC Europe 2012) took a plain block-breaker and added particles, screen shake, sound and animation live on stage without changing rules; it is still the canonical demo of juice. — [GDC Vault](https://gdcvault.com/play/1016789/Juice-It-or-Lose); [summary](https://gamejuice.pages.dev/resources/juice-it-or-lose-it)
- Jan Willem Nijman (Vlambeer), "The Art of Screenshake" (2013): a top-down shooter improved step by step with screenshake, hit pause, knockback and similar. — [DEV summary](https://dev.to/dat_one_dev/the-art-of-screen-shake-33bi); [effects breakdown recreation](https://dkliao.itch.io/the-art-of-screenshake-recreation/devlog/451576/quick-breakdown-of-all-the-effects)
- Screen-shake restraint: developers report repeatedly reducing shake after player feedback and adding a global shake toggle; shakes stack, so they must be capped. — [itch.io dev post](https://itch.io/post/1671105); [screen shake guide](https://gamejuice.pages.dev/articles/screen-shake-guide)
- Camera shake and abrupt camera motion during running cause nausea (Gears of War 4 example). — [Game Developer, Buehler 2019](https://www.gamedeveloper.com/design/third-person-camera-view-in-games-a-record-of-the-most-common-problems-in-modern-games-solutions-taken-from-new-and-retro-games)
- Hollow Knight: Silksong (2025): reviewers praised "twitchy acrobatic controls", Hornet controlling "so tightly and fluidly that you won't want to stand still". — [GamesRadar](https://www.gamesradar.com/games/action/hollow-knight-silksong-review); [Destructoid](https://www.destructoid.com/?p=1116948); [Push Square](https://www.pushsquare.com/reviews/ps5/hollow-knight-silksong)
- Hades II (2025): praise focuses on the combat loop ("keeps you hooked... even as you die"); Kotaku more mixed on extra systems becoming a chore. — [VGC](https://www.videogameschronicle.com/review/hades-2/); [Kotaku](https://kotaku.com/hades-ii-the-kotaku-review-2000628064)
- Astro Bot (2024): haptics change with the surface the robot walks on; Game Informer says it uses haptics and motion better than any PS5 game; Digital Trends calls Team Asobi possibly the most skilled studio at game feel. GDC 2025 talk "Feel the World: The DualSense Experience Behind ASTRO BOT". — [TechRadar](https://techradar.com/gaming/astro-bot-has-reminded-me-why-i-fell-in-love-with-the-dualsense-controller); [Game Informer](https://gameinformer.com/review/astro-bot/a-smile-inducing-masterpiece); [Digital Trends](https://qa2.www.digitaltrends.com/gaming/astro-bot-review-ps5-dualsense)
- Hi-Fi Rush (2023): rhythm-synced vibration is credited, but reviews disagree on how well it uses DualSense. — [Impulse Gamer](https://www.impulsegamer.com/hi-fi-rush-ps5-review/); contradicted by [SI](https://videogames.si.com/reviews/hi-fi-rush-ps5-review)
- Balatro (2024): every scoring event stacks card motion, counting numbers, particles, shake and sound; "strip the animations and sounds and you have a calculator". Showing each Joker trigger one at a time also teaches the player which combos matter. Built on LÖVE. — [blakecrosley design guide](https://blakecrosley.com/guides/design/balatro); [80.lv](https://80.lv/articles/balatro-s-card-movements-shaders-recreated-in-unity)
- Research on haptics as juice: vibrotactile embellishments measurably improved player experience. — [U. Waterloo Haptic Experience Lab](https://uwaterloo.ca/haptic-experience-lab/projects/juicy-haptic-design-vibrotactile-embellishments-can-improve)

### Inferences
- A practical "modern feel" checklist for a small team: (1) input buffer of several frames on all actions including menus; (2) coyote time and corner correction for any jumping or ledge interaction; (3) attacks start their first active frame quickly and can be cancelled into a dodge after the hit lands; (4) every hit has 3–5 synchronized layers (hit-stop, flash, small knockback, sound with pitch variation, particles or number pop); (5) shake is small, directional, short, capped and has a slider; (6) haptics if on controller.
- Feel comes from tuning, not features: someone on the team should "own" feel and tune it against a reference game.

### Gaps
- No authoritative frame counts from Team Cherry, Supergiant or Team Asobi; numbers above are community estimates.
- I did not find a single 2025–2026 survey ranking "best feeling" games; the benchmarks are drawn from review praise.

## 2. What makes combat feel good in small games without expensive animation?

### Takeaway
Small hits avoid the costly part (many-frame 3D character animation with blending) by using views and abstractions where feedback is cheap: top-down or side views, auto-attacks, cards and numbers, physics objects. Their "feel" comes from feedback layering, fast loops and build choices, not animation fidelity.

### Cited Findings
- Vampire Survivors: attacks fire automatically on intervals; the player only moves and chooses builds, making it easy to learn and "shockingly addictive". Its success is attributed to psychology (competence, autonomy, near misses, reward loops) rather than production values. — [The Conversation](https://theconversation.com/vampire-survivors-how-developers-used-gambling-psychology-to-create-a-bafta-winning-game-203613); [SI](https://videogames.si.com/features/vampire-survivors-satisfying-good)
- Brotato kept the top-down survivors formula but shortened waves, shrank the map and added Isaac-style item synergies. — [Adrian Hon](https://adrianhon.substack.com/p/brotato); [CGM](https://www.cgmagonline.com/review/brotato-pc-review/)
- Balatro shows that card/number combat can feel physical through motion, sound and counting animation. — [blakecrosley](https://blakecrosley.com/guides/design/balatro)
- One tutorial note: Balatro-level juice on every action works because its loop is punchy; slow games would find that much juice tiring. — [Godot juice lesson](https://bjamba.github.io/teach-me-engineering/learn-godot/module-06-juice-polish/lesson-01-tweens-feedback.html)
- Ball X Pit (2025) is cited by GameDiscoverCo as an example of short "runs" being consumable in 20 minutes. — [GameDiscoverCo](https://newsletter.gamediscover.co/p/why-sessionability-radically-affects)

### Inferences
- Cheap-but-good combat ingredients: tweens (squash/stretch, scale pop), flash-white on hit, knockback, hit-stop, damage numbers, particles, layered sound, and a clear telegraph before enemy attacks. All are code-driven, not animation-driven.
- Viewpoints that hide animation cost: top-down, isometric, side-on 2D, or fixed/pulled-back 3D camera where characters are small on screen.
- Abstract combat (cards, auto-battlers, tactics, survivors-likes) moves the "skill" into decisions, so animation quality matters less.

### Gaps
- No primary developer postmortem (poncle, Blobfish, LocalThunk) on combat-feel techniques was fetched.

## 3. UI/UX trends: diegetic and minimal HUD, readability, accessibility; what UI looks dated?

### Takeaway
The trend is toward less persistent, contextual HUD (show info when relevant), readable large fonts, and a standard accessibility menu (remapping, subtitle options, text size, shake/flash toggles). Minimalism is not automatically better: new players must still see critical prompts.

### Cited Findings
- A 2026 University of Bonn study codes 30 Game of the Year nominees 2014–2025 on four HUD minimalism dimensions: diegetic integration, persistence, density, contextuality, plus player perception data (abstract could not be fetched; page blocked automated access). — [bonndoc](https://bonndoc.ulb.uni-bonn.de/xmlui/handle/20.500.11811/14207)
- Unity's UI guide uses the four-type framework (diegetic, non-diegetic, spatial, meta) and names Dead Space as the classic diegetic example (health on the suit). — [Unity blog](https://unity.com/blog/video-game-ui-ux-basics)
- Caveat on minimalism: test with new players; if they miss critical prompts, the design fails however "minimal" it looks. — [dev.to 2025 trends](https://dev.to/red_apple_technologies/game-uiux-design-trends-and-best-practices-for-2025-e25) (low authority)
- Subtitle baseline: background contrast toggle, placement that doesn't cover other text, font size control; captions for non-dialogue sounds are often missing. Remapping often only covers gameplay, not menus. — [PC Gamer](https://www.pcgamer.com/5-often-overlooked-videogame-accessibility-features/); [PC Gamer](https://www.pcgamer.com/most-games-today-still-hide-common-avoidable-accessibility-issues)
- Microsoft published Accessibility Feature Tags (v2, March 2025) so players can filter catalogues by features; Xbox lists difficulty settings, adjustable font size, button remapping as common features. Apple added Accessibility Nutrition Labels in 2025. — [Microsoft Learn](https://learn.microsoft.com/gaming/accessibility/accessibility-feature-tags); [Xbox Wire, May 2025](https://news.xbox.com/en-us/2025/05/15/global-accessibility-awareness-day-2025-xbox/); [AFB](https://afb.org/blog/entry/a11y-gaming-acess-inclusion)
- Game UI Database (Edd Coates) 2.0, Aug 2024: 55,000+ screenshots, 1,700+ videos, 1,341 games, filterable by screen type, HUD element, colour; now useful for animation and feel references too. — [Game Developer](https://gamedeveloper.com/design/game-ui-database-relaunches-with-new-features-video-support-and-over-55-000-screenshots); [Creative Bloq](https://www.creativebloq.com/3d/video-game-design/game-ui-database-20-is-the-ultimate-free-reference-tool-for-game-designers)

### Inferences (no single source lists "dated UI tells"; these are synthesis)
- Dated tells: always-on cluttered HUD; tiny or low-contrast fonts; walls of text in dialogs; menus that ignore mouse or controller (or cannot be navigated by both); no rebinding; no subtitle size/background; static UI with no transitions or sound; modal popups that block play; generic engine-default buttons and fonts.
- Modern tells: UI animates in/out with short tweens and sound; info appears in context (health shown when damaged); icons plus short text; consistent input prompts that switch with the device in use; options menu with accessibility, shake and flash toggles from day one.

### Gaps
- Could not read the Bonn study's results. No quantitative source on which UI elements players call "dated".

## 4. Onboarding: first 5–10 minutes, session length, Steam demos and the 2-hour refund window

### Takeaway
Teach by doing in a low-penalty space, reveal mechanics gradually, and get to the core fun fast; demos with longer median playtime correlate with more successful games. The Steam 2-hour refund window means the first two hours must both hook and not "finish" the experience.

### Cited Findings
- Celia Hodent ("The Gamer's Brain" / "Dans le cerveau du gamer"): learning by doing in a meaningful context is especially effective in games. — [Medium (French)](https://medium.com/p/5ec8362b34c3); five-step Fortnite onboarding summary referenced at [Acagamic](https://acagamic.com/newsletter/2023/04/04/dont-spook-the-newbies-unveiling-5-proven-game-onboarding-techniques/) (steps not verified)
- Games use the first hour as a learning space with low-penalty mistakes; complex games avoid front-loading mechanics. — [UX Collective](https://uxdesign.cc/games-ux-building-the-right-onboarding-experience-a6e99cf4aaea); [UX Collective](https://uxdesign.cc/using-video-games-to-learn-about-product-onboarding-15e3d431ae79)
- Players retain better when they practice actions while learning them. — [Roblox docs](https://create.roblox.com/docs/en-us/production/game-design/onboarding-techniques)
- Balatro teaches through step-by-step visual scoring rather than a tutorial text. — [blakecrosley](https://blakecrosley.com/guides/design/balatro)
- Demo benchmark (Zukowski, 2022 survey data): median of median demo playtime by revenue tier = 7, 18, 38, 65 minutes (lowest to highest earners); about 14 min overall median from ~130 games (secondary summary). — [How To Market A Game](https://howtomarketagame.com/2022/10/26/what-is-a-good-median-play-time-for-a-demo-benchmark/); [steampageanalyzer](https://www.steampageanalyzer.com/blog/how-long-should-a-steam-demo-be)
- June 2026 Next Fest demo-player-to-wishlist conversion: 30th pct 15.9%, median 19.3%, 70th pct 23.2%; Zukowski advises not to redesign tutorials based on conversion alone, and to make a demo anyway. — [How To Market A Game, June 2026](https://howtomarketagame.com/2026/06/30/nobody-plays-demos-and-that-is-ok/)
- Steam refund policy: refund within 14 days if under 2 hours played. Paddle Paddle Paddle (2026) reported 55,000+ refunds because skilled players finish in 1–2 hours; developer asked Valve to show expected playtime. Summer of '58 dev (2021) left development over the same issue. — [GamesRadar](https://gamesradar.com/games/dev-tells-valve-to-fix-steams-exploitable-2-hour-refund-policy-as-over-55-000-players-refund-his-short-game-and-even-brag-about-it-in-reviews); [PC Gamer](https://www.pcgamer.com/indie-dev-leaves-industry-indefinitely-thanks-to-exploitation-of-steams-refund-policy)
- Session length: MIDiA reports 40% of PC gamers play under 5 hours a week and many don't finish games. GameDiscoverCo argues "sessionability" (short runs, e.g. two runs in 20 minutes) drives success. — [MIDiA](https://www.midiaresearch.com/blog/the-case-for-more-digestable-games-over-a-third-of-console-and-pc-gamers-play-less-than-5-hours-a-week); [GameDiscoverCo](https://newsletter.gamediscover.co/p/why-sessionability-radically-affects)

### Inferences
- First-minutes checklist: player in control within ~1 minute (no long intro, skippable logos/cutscenes); core verb used in first 30 seconds; one new mechanic at a time introduced by a situation, not a text box; first "wow"/power moment within 5–10 minutes; first run or session ends in under 20–30 minutes with a reason to start another.
- The 2-hour refund window means a short or clunky first hour costs real money: a game that feels bad in 10 minutes gets refunded; a game that ends within 2 hours also gets refunded. Replayable loops (runs) protect against both.

### Gaps
- No 2025–2026 primary data on median Next Fest demo playtime; the tiered benchmark is from 2022.
- Hodent's actual five-step onboarding list was not verified.

## 5. Why do tiny-team 3D third-person action games feel "clunky", and which genres/camera choices avoid it?

### Takeaway
Third-person 3D action multiplies the hard parts: camera control and collision, root-motion animation versus responsiveness, lock-on, many blended animations, and enemy readability in 3D space. Each needs heavy tuning; small teams usually under-tune them, and players compare the result to AAA and Souls-likes. Fixed or top-down cameras, 2D, and abstract combat avoid most of these problems.

### Cited Findings
- Developers attribute 3D "clunky" feel mostly to camera: rotation responsiveness, camera drag, follow lag; a well-liked reference controller had no camera lag, no physics simulation and no root-motion positioning. Physics-based controllers are a low-level choice that can't be tuned out. — [Unity Discussions: 3rd person game feel](https://discussions.unity.com/t/3rd-person-game-feel/693950)
- Root motion makes movement stiff; turning it off for responsiveness can create foot-slide and "clunky" look — a lose-lose without lots of animation work. — [itch.io dev post](https://itch.io/post/9906780); [itch.io](https://itch.io/post/10068466)
- Common third-person camera problems: shoulder offset misaligning aim; foliage/geometry blocking the view; camera bouncing off walls and big enemies (AC Syndicate, Dark Souls 3); nausea from shake. Solutions: re-center in combat, dither or silhouette obstructions, camera "whiskers" (A Hat in Time), lagging camera boom, or fixed camera (Super Mario 3D World); have one person own the camera ("feel engineer" on Journey). — [Game Developer, Buehler](https://www.gamedeveloper.com/design/third-person-camera-view-in-games-a-record-of-the-most-common-problems-in-modern-games-solutions-taken-from-new-and-retro-games)
- Action cameras are often sluggish, lock-on inconsistent; Platinum Games cited as cameras that rarely get in the way. — [Exputer](https://exputer.com/features/action-game-camera-bad/)
- Fixed-angle 3D avoids camera problems by giving the designer control of the view. — [TV Tropes: Camera Screw](https://tvtropes.org/pmwiki/pmwiki.php/Main/CameraScrew)
- Tank controls are polarizing; some PS1-style horror uses them deliberately for atmosphere, but many players "despise" them. — [itch.io](https://itch.io/post/14551274); [itch.io](https://itch.io/post/14554563)
- Complaints about combat with "no real weight" recur in reviews of small games. — [Gamezebo SpaceTanks review](https://www.gamezebo.com/reviews/spacetanks-review/)

### Inferences
- "Dated/clunky" tells list: tank or input-relative-to-character movement; slow turn rates; floaty jump (low gravity, no fall acceleration, no variable height); attacks with long wind-up and no cancel; inputs dropped during animations (no buffer); no hit-stop or hit reaction (enemy ignores hits); camera that lags, clips walls, or needs constant manual correction; lock-on that flips targets; long unskippable intros, wall-of-text tutorials; menus that don't support mouse and controller; no remapping or subtitle options; fixed low frame rate or input lag.
- Safer genre/camera choices for a tiny team: 2D side-on (platformer/metroidvania), top-down or isometric action (Hades-like, survivors-like), tactics/turn-based or card combat (Balatro, Slay the Spire, Into the Breach), physics toys where wobble is the point. If 3D is required, a fixed or high, pulled-back camera with small characters and code-driven feedback reduces the animation and camera burden.

### Gaps
- No sourced 2025–2026 review roundup specifically naming tiny-team 3D action games as clunky; evidence is from developer forums and camera-design articles.
