# Project Planetio: instructions for Claude

Unity mobile game (Android first), solo developer. Scripts live in `Assets/Scripts`. See `README.md` for the game design.

## Language

- The user speaks Greek. Always answer in **simple Greek**.
- Keep technical terms in English (e.g. "το `Health` component", "κάνε commit", "το prefab", "null check"). Do not translate code, API names, file paths, error messages or Unity menu names.
- Short sentences, everyday words. Explain a technical term the first time it appears.
- Code, code comments, commit messages and docs stay in **English** (same style as the existing code: plain English comments that explain *why*).

## Model split

- **Planning and decisions: Opus** (latest, currently Opus 5.6; the main session). Reading the code, deciding what to change, designing systems, reviewing, and answering questions all happen in the main session. The user should run the main session on Opus (`/model opus`).
- **Writing code: Sonnet** (latest, currently Sonnet 5.5). When code has to be written or edited, the main session makes the plan and then gives the implementation to a subagent with the Agent tool and `model: "sonnet"`. This counts as an explicit request from the user to use subagents for code writing.
  - Give the subagent a complete brief: the exact files, what to change, the constraints below, and how to check the result. It starts with no context.
  - Small changes (a typo, one line, a value) can be done directly in the main session; spawning a subagent for them costs more than it saves.
  - After the subagent finishes, the main session reads the diff, checks it against the plan, and reports to the user in Greek.
- **Hardest tasks only: Fable** (currently Fable 5.2), through the Agent tool with `model: "fable"`. It costs a lot of tokens, so avoid it by default.
  - Use it only when Opus has already tried and failed twice on the same problem (e.g. a bug whose cause is still unknown), or for a design that is very hard to undo and that Opus cannot settle (e.g. the multiplayer or cloud save architecture).
  - Ask the user first, in one sentence: what the problem is and why Opus is not enough. Without a yes, stay on Opus.
  - One Fable agent at a time, with a narrow question and the exact files to read. It returns the diagnosis or the plan; Sonnet still writes the code.
  - Never use it for routine features, UI, models, tests, reviews or searches.

## How to write code (ponytail)

Every code change, by the main session or by a subagent, follows the `ponytail` skill (level: full):

- The smallest change that fully solves the task. No speculative features, options or layers.
- Reuse what is already in the project before adding new code (e.g. `ProjectilePool`, `Health.All`, `NavGrid`, the stats ScriptableObjects).
- Prefer Unity / C# built-ins over new packages.
- Delete dead code you touch rather than working around it.
- If a shortcut is taken on purpose, mark it with a `// shortcut:` comment that names its limit.
- When useful, end with short ponytail suggestions (what could be simpler, deleted or merged). Suggestions only: do not apply them without the user's OK.

## Best practices and performance

Always follow C# and Unity best practices. The goal is the best possible performance, so the game runs smoothly on many devices, including low-end Android phones, with little memory (RAM) and little storage (build size).

- **CPU:** no allocations in `Update`/`FixedUpdate`/`LateUpdate` (no `new` of classes/arrays, no LINQ, no string building, no boxing). Cache `GetComponent`, `Camera.main` and `Find*` results instead of calling them every frame. Use the `NonAlloc` physics queries with reused buffers. Avoid work that grows as O(n²) with the number of enemies or bullets.
- **Memory:** pool objects that spawn often (bullets, effects, damage numbers) instead of `Instantiate`/`Destroy`. Destroy runtime-created meshes, materials and textures when they are no longer needed. Avoid lists and dictionaries that only grow.
- **Storage / build size:** no new packages or assets unless they are really needed. Remove unused packages and assets. Use compressed textures and audio with sizes that fit a phone.
- **Rendering:** keep draw calls and overdraw low (shared materials, no needless transparent layers, shadows only where they matter). UI: split canvases that change often from static ones, and set `raycastTarget = false` on graphics that are not clicked.
- When there is a trade-off between a clever feature and performance, say so to the user and recommend the faster option. Exception: for graphics, prefer the more realistic look as long as the frame rate stays stable, and scale it down on LOW and MEDIUM.

## Explaining changes to the user

Every time you write new code or change existing code, explain afterwards **in simple Greek** (technical terms in English):

- **Τι άλλαξε:** which files and which parts (`file_path:line`).
- **Γιατί:** what problem it solves, or what it adds.
- **Τι σημαίνει για το παιχνίδι:** what the user will see or feel differently in the game.
- **Performance:** whether it affects speed, memory or build size, and how.

Keep it short and clear, as if explaining to someone who did not see the code. A subagent's changes are explained by the main session.

## Project conventions

- Hyperrealistic graphics come first, at a stable 60 FPS on a mid-range phone (120 FPS is no longer a target). Low-end phones use the LOW graphics setting. See "Best practices and performance" above.
- Tunable numbers go in the stats assets (`Assets/Scripts/stats`), not hard-coded in behaviour scripts.
- Scripts set themselves up in code where possible (Rigidbody settings, UI, singletons that create themselves), so the scene needs little manual wiring. Keep it that way.
- Statics must be reset with `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` (Enter Play Mode without domain reload).
- Commit or push only when the user asks.
