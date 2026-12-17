# Fonts for UI mockups

All families are SIL OFL 1.1 (license text next to each font: `OFL-<Family>.txt`). Cyrillic checked with fontTools against А-Яа-яЁё (66 letters). Paths in snippets are relative to an HTML file in `docs/ui-redesign/<dir>/` (use `../fonts/` there; from `docs/ui-redesign/` itself use `fonts/`). Ready-to-include CSS with every face: `fonts/fonts.css` (include with `<link rel="stylesheet" href="../fonts/fonts.css">`).

| Family | License | Cyrillic А-Яа-яЁё | Suggested role |
|---|---|---|---|
| Alegreya Sans | OFL (OFL-AlegreyaSans.txt) | yes | game body text / UI labels (current game font) |
| Alegreya SC | OFL (OFL-AlegreyaSC.txt) | yes | headings, small caps (current game font) |
| Kurale | OFL (OFL-Kurale.txt) | yes | fantasy titles, window headers (current game font) |
| Inter | OFL (OFL-Inter.txt) | yes | clean modern UI / numbers (variable 100-900) |
| IBM Plex Sans | OFL (OFL-IBMPlexSans.txt) | yes | technical / dashboard UI (variable) |
| Rubik | OFL (OFL-Rubik.txt) | yes | rounded friendly UI, casual (variable 300-900) |
| PT Sans | OFL (OFL-PTSans.txt) | yes | neutral humanist body text |
| Marck Script | OFL (OFL-MarckScript.txt) | yes | handwritten: letters, chronicle, notes |
| Ruslan Display | OFL (OFL-RuslanDisplay.txt) | yes | ornate old-Russian display titles |
| Press Start 2P | OFL (OFL-PressStart2P.txt) | yes | 8-bit pixel headings (wide, use small) |
| VT323 | OFL (OFL-VT323.txt) | NO (missing ЁАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюяё) | terminal pixel text, numbers |
| Silkscreen | OFL (OFL-Silkscreen.txt) | NO (missing ЁАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюяё) | tiny caps pixel labels |
| Jersey 10 | OFL (OFL-Jersey10.txt) | NO (missing ЁАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюяё) | condensed pixel display / counters |
| Tiny5 | OFL (OFL-Tiny5.txt) | yes | 5px pixel text (variable axes) |
| Monomakh | OFL (OFL-Monomakh.txt) | yes | medieval Slavic display titles |
| Cormorant | OFL (OFL-Cormorant.txt) | yes | elegant serif titles (variable 300-700) |
| EB Garamond | OFL (OFL-EBGaramond.txt) | yes | book serif body / quotes (variable) |

## @font-face snippets

### Alegreya Sans
```css
@font-face { font-family: 'Alegreya Sans'; src: url('../fonts/AlegreyaSans-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
@font-face { font-family: 'Alegreya Sans'; src: url('../fonts/AlegreyaSans-Bold.ttf') format('truetype'); font-weight: 700; font-style: normal; }
```

### Alegreya SC
```css
@font-face { font-family: 'Alegreya SC'; src: url('../fonts/AlegreyaSC-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
@font-face { font-family: 'Alegreya SC'; src: url('../fonts/AlegreyaSC-Bold.ttf') format('truetype'); font-weight: 700; font-style: normal; }
```

### Kurale
```css
@font-face { font-family: 'Kurale'; src: url('../fonts/Kurale-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Inter
```css
@font-face { font-family: 'Inter'; src: url('../fonts/Inter-Variable.ttf') format('truetype'); font-weight: 100 900; font-style: normal; }
```

### IBM Plex Sans
```css
@font-face { font-family: 'IBM Plex Sans'; src: url('../fonts/IBMPlexSans-Variable.ttf') format('truetype'); font-weight: 100 900; font-style: normal; }
```

### Rubik
```css
@font-face { font-family: 'Rubik'; src: url('../fonts/Rubik-Variable.ttf') format('truetype'); font-weight: 100 900; font-style: normal; }
```

### PT Sans
```css
@font-face { font-family: 'PT Sans'; src: url('../fonts/PTSans-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
@font-face { font-family: 'PT Sans'; src: url('../fonts/PTSans-Bold.ttf') format('truetype'); font-weight: 700; font-style: normal; }
```

### Marck Script
```css
@font-face { font-family: 'Marck Script'; src: url('../fonts/MarckScript-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Ruslan Display
```css
@font-face { font-family: 'Ruslan Display'; src: url('../fonts/RuslanDisplay-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Press Start 2P
```css
@font-face { font-family: 'Press Start 2P'; src: url('../fonts/PressStart2P-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### VT323
```css
@font-face { font-family: 'VT323'; src: url('../fonts/VT323-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Silkscreen
```css
@font-face { font-family: 'Silkscreen'; src: url('../fonts/Silkscreen-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
@font-face { font-family: 'Silkscreen'; src: url('../fonts/Silkscreen-Bold.ttf') format('truetype'); font-weight: 700; font-style: normal; }
```

### Jersey 10
```css
@font-face { font-family: 'Jersey 10'; src: url('../fonts/Jersey10-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Tiny5
```css
@font-face { font-family: 'Tiny5'; src: url('../fonts/Tiny5-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Monomakh
```css
@font-face { font-family: 'Monomakh'; src: url('../fonts/Monomakh-Regular.ttf') format('truetype'); font-weight: 400; font-style: normal; }
```

### Cormorant
```css
@font-face { font-family: 'Cormorant'; src: url('../fonts/Cormorant-Variable.ttf') format('truetype'); font-weight: 300 700; font-style: normal; }
```

### EB Garamond
```css
@font-face { font-family: 'EB Garamond'; src: url('../fonts/EBGaramond-Variable.ttf') format('truetype'); font-weight: 100 900; font-style: normal; }
```
