# Промт для следующей сессии (скопировать целиком)

Продолжаем вторую итерацию, этап 6 (внедрение волнами). Ветка `iteration-2` (проверь `git branch --show-current`, `git checkout -b` не нужен). Перед работой прочитай по порядку:
1. `docs/iteration2/WAVES.md` (где остановились, красные блокеры, переходящее открытое);
2. `docs/iteration2/AGENT_RULES.md` (правила потоков-агентов, их надо давать каждому агенту);
3. `docs/iteration2/06_plan.md` (редакция 3; раздел 2.5 — следующая волна 3a-показ, 2.6 — 3b), `03_combat_design.md` (§16, §17 важнее §0–15), `04_ui_design.md`, `05_progression.md` (§9);
4. хвост `docs/PROGRESS.md` (волны 0, 1, 2∥3a), `docs/iteration2/PROGRESS-3a-notes.md`, `docs/iteration2/_blockers.md`, `docs/iteration2/WAVES-wiring.md`, `docs/adr/0031…0038`.

Сделано и закоммичено: волна 0, волна 1, волна 2 ∥ ядро 3a. Два красных теста-блокера (их надо снять в 3b, пороги не ослаблять): `SiegeStandTests` М12 и `BotSimulationTests.OrcsRaid…(residents: 12)` (солдаты живы в 3 из 8 набегов).

Что делать: волна 3a-показ (потоки 3a-3 «Показ боя», 3a-5 «Знакомство», 3a-7 «Режим боя: оборона»), затем 3b (сначала мораль и бегство, окно «Войско», сбор, карточка цели; отряд-сущность с миграцией v25 — на Fable только по моей отдельной команде), затем 4a, 4b, 5, этап 7 (критик по диффу). Ответы на вопросы плана — рекомендованные варианты (§5.1, §17.15), остальное по §5.2.

Порядок работы: каждый поток — в отдельном `git worktree` (`.claude/worktrees/`, в новом сначала `ln -s /Users/krip/Gemini/Games/1/.tools .tools`), один файл правит один агент. После волны: слияние веток, `UPDATE_GOLDEN=1` для реплеев и `bot_raid_12`, сборка без предупреждений, все тесты (Simulation гонять в фоне через агента: идёт ~11 мин, лимит одной команды 10 мин), `tools/smoke.sh`, снимки в `docs/iteration2/media/`, запись в `PROGRESS.md` и ADR, обновление `WAVES.md`, git commit (Conventional Commits с ID требований), короткий отчёт. `git push` не делать. Экономь лимит: не больше 3–4 параллельных агентов, Fable не использовать без моей команды, Opus только на ядро боя и сохранения, остальное Sonnet/Haiku. Остановиться при остатке недельного лимита ≈ 15 %, предварительно обновив `WAVES.md`.

Права (если я их вернул — можно использовать `git mv` и `rm`): после этого сделай отложенное в `WAVES.md`: переименовать `SortieRules` в `DefenseCommander` (`git mv`), удалить `src/Game/Ui/CostText.cs` и шрифт Pixelify, подключить `GroupRequested → StorageWindow.OpenOn`, кнопки «Производство» и «Летопись» в `WindowButtons`; убрать пустой файл `tests/Core.Tests/Simulation/DebugRaidProbeTests.cs`, `scratch_*.txt` в старых worktree и лишние worktree (`git worktree remove`), если разрешено.

# Права: что вернуть вручную (я сам свои права не меняю)

Файл `.claude/settings.local.json` (не в git, хранится только у вас). В списке `deny` стоят ограничения ночного режима. Чтобы вернуть обычный режим, удалите из `deny` строки:
`Bash(rm:*)`, `Bash(find:*)`, `Bash(sed:*)`, `Bash(cp:*)`, `Bash(mv:*)`, `Bash(git -C:*)`, `Bash(git worktree remove:*)`, `Bash(git worktree prune:*)`, `Bash(git branch -d:*)`, `Bash(git branch -D:*)`, `Bash(curl:*)`, `Bash(wget:*)`, `Bash(gh:*)`, `Bash(python3 -c:*)`, `Bash(python -c:*)`.
Оставьте `Bash(git push:*)`, `sudo`, `ssh`, `scp`, `brew`, `npm`, `git reset/clean/restore/stash/rebase/config` — они защищают репозиторий и согласованы с CLAUDE.md. Для чистки лишних веток `iteration-2-w*` и worktree нужны `git worktree remove` и `git branch -d`.
Быстрый способ: выполнить `/permissions` в Claude Code и удалить правила в интерфейсе, либо открыть файл и правками убрать строки выше.
