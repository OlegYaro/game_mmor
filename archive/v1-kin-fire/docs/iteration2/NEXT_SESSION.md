# Промт для следующей сессии (скопировать целиком)

Продолжаем вторую итерацию, этап 6 (внедрение волнами). Ветка `iteration-2` (проверь `git branch --show-current`, `git checkout -b` не нужен). Перед работой прочитай по порядку:
1. `docs/iteration2/WAVES.md` (где остановились, красные блокеры, переходящее открытое);
2. `docs/iteration2/AGENT_RULES.md` (правила потоков-агентов, их надо давать каждому агенту);
3. `docs/iteration2/06_plan.md` (редакция 3; раздел 2.5 — следующая волна 3a-показ, 2.6 — 3b), `03_combat_design.md` (§16, §17 важнее §0–15), `04_ui_design.md`, `05_progression.md` (§9);
4. хвост `docs/PROGRESS.md` (волны 0, 1, 2∥3a), `docs/iteration2/PROGRESS-3a-notes.md`, `docs/iteration2/_blockers.md`, `docs/iteration2/WAVES-wiring.md`, ADR 0031, 0032, 0033, 0038 (номера 0034–0037 зарезервированы планом для 3b, 4a/4b, 5 — не занимать и не искать).

Сделано и закоммичено: волна 0, волна 1, волна 2 ∥ ядро 3a. Два красных теста-блокера (их надо снять в 3b, пороги не ослаблять): `SiegeStandTests` М12 и `BotSimulationTests.OrcsRaid…(residents: 12)` (солдаты живы в 3 из 8 набегов).

Что делать: волна 3a-показ (потоки 3a-3 «Показ боя», 3a-5 «Знакомство», 3a-7 «Режим боя: оборона»), затем 3b (сначала мораль и бегство, окно «Войско», сбор, карточка цели; отряд-сущность с миграцией v25 — на Fable только по моей отдельной команде), затем 4a, 4b, 5, этап 7 (критик по диффу). Ответы на вопросы плана — рекомендованные варианты (§5.1, §17.15), остальное по §5.2.

Порядок работы: каждый поток — в отдельном `git worktree` (`.claude/worktrees/`, в новом сначала `ln -s /Users/krip/Gemini/Games/1/.tools .tools`), один файл правит один агент. После волны: слияние веток, `UPDATE_GOLDEN=1` для реплеев и `bot_raid_12`, сборка без предупреждений, все тесты (Simulation гонять в фоне через агента: идёт ~11 мин, лимит одной команды 10 мин), `tools/smoke.sh`, снимки в `docs/iteration2/media/`, запись в `PROGRESS.md` и ADR, обновление `WAVES.md`, git commit (Conventional Commits с ID требований), короткий отчёт. `git push` не делать. Экономь лимит: не больше 3–4 параллельных агентов, Fable не использовать без моей команды, Opus только на ядро боя и сохранения, остальное Sonnet/Haiku. Остановиться при остатке недельного лимита ≈ 15 %, предварительно обновив `WAVES.md`.

Отложенное, (а) требует прав (`git mv`, `git rm`, `rm`; если права не возвращены — не обходить, оставить в `_blockers.md`):
- `git mv` `SortieRules` → `DefenseCommander` (с правкой ссылок и тестов);
- `git rm src/Game/Ui/CostText.cs` И убрать строку `src/Game/Ui/CostText.cs|3|…` из `tests/Core.Tests/Architecture/UiStyleBan.allow.txt` (иначе `UiStyleBanTests` красный);
- удалить шрифт Pixelify целиком: `.ttf`, `.import`, `licenses/font-PixelifySans-OFL.txt`, запись в `data/audio/credits.json`;
- убрать пустой `tests/Core.Tests/Simulation/DebugRaidProbeTests.cs`, `scratch_*.txt` в worktree и лишние worktree/ветки (`git worktree remove`, `git branch -d`).
(б) требует кода, а не прав: метод `StorageWindow.OpenOn(group)` и подключение `hud.Resources.GroupRequested`; кнопки «Производство» и «Летопись» в `WindowButtons` с учётом двухрядной панели при холсте 1536 (W2F-4).

# Права: что вернуть вручную (я сам свои права не меняю)

Файл `.claude/settings.local.json` (не в git, хранится только у вас). В списке `deny` стоят ограничения ночного режима. Чтобы вернуть обычный режим, удалите из `deny` строки:
`Bash(rm:*)`, `Bash(find:*)`, `Bash(sed:*)`, `Bash(cp:*)`, `Bash(mv:*)`, `Bash(git -C:*)`, `Bash(git worktree remove:*)`, `Bash(git worktree prune:*)`, `Bash(git branch -d:*)`, `Bash(git branch -D:*)`, `Bash(curl:*)`, `Bash(wget:*)`, `Bash(gh:*)`, `Bash(python3 -c:*)`, `Bash(python -c:*)`.
Оставьте `Bash(git push:*)`, `sudo`, `ssh`, `scp`, `brew`, `npm`, `git reset/clean/restore/stash/rebase/config` — они защищают репозиторий и согласованы с CLAUDE.md. Для чистки лишних веток `iteration-2-w*` и worktree нужны `git worktree remove` и `git branch -d`.
Одного снятия `deny` недостаточно для режима «не спрашивать»: `git mv` и `git rm` нет ни в `deny`, ни в `allow`, значит в ночном режиме они отклоняются. Добавьте в `allow`: `Bash(git mv:*)`, `Bash(git rm:*)`, `Bash(rm:*)`, `Bash(git worktree remove:*)`, `Bash(git branch -d:*)` — либо ведите следующую сессию в интерактивном режиме с подтверждениями.
Быстрый способ: выполнить `/permissions` в Claude Code и удалить правила в интерфейсе, либо открыть файл и правками убрать строки выше.
