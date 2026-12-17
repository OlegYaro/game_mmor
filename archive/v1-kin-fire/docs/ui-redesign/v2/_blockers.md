# Блокеры ночного прогона (ui-redesign v2)

## Сцены (`shared/scenes.*`)
- Удалить временные рендеры самопроверки (нужен `rm`, запрещён в ночном режиме):
  `docs/ui-redesign/v2/shared/_sheet.png`, `docs/ui-redesign/v2/shared/_strip.png`, `docs/ui-redesign/v2/shared/_zoom.png`.
  Итоговый контактный лист: `docs/ui-redesign/v2/shared/scenes-test.png`.

## Стиль `vitrail`
- Удалить служебную страницу проверки шрифтов (нужен `rm`): `docs/ui-redesign/v2/styles/vitrail/_fonttest.html`. В макетах не используется.
- Пожелание к `shared/scenes.js` (не блокирует): сцена для жителя и для лагеря орков. Сейчас в `vitrail` карточка жителя берёт сцену `field/work`, а досье лагеря собрано из спрайтов ×2 прямо в странице.
