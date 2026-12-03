/* Pixel icons 12x12 (palette letters), drawn once into data URLs and shown at x2/x3 with pixelated scaling. */
(function (root) {
'use strict';
const CR = root.CR = root.CR || {};
const C = {
  k: '#1b1508', w: '#f2f5f8', s: '#b9c1ca', d: '#6f7a88', g: '#f0d48a', G: '#b48d3e', b: '#a06a3a', B: '#5a381c',
  r: '#d4523f', R: '#7a1c16', u: '#5a8ad8', U: '#2e4f8e', e: '#7fd39a', E: '#2f7a4a', o: '#f0b04a', y: '#a8a39a', Y: '#6c675f', p: '#e2b48a'
};
const I = {
  attack: [
    '..........ww', '.........wsk', '........wsk.', '.......wsk..', '......wsk...', '..G..wsk....',
    '..GGwsk.....', '...GGk......', '..bkGG......', '.bk..G......', 'bk..........', 'k...........'],
  hold: [
    '..kkkkkkkk..', '.kuuuuuuuuk.', '.kuwwuuuUUk.', '.kuwguuuUUk.', '.kuuuuuuUUk.', '.kuuuuuuUUk.',
    '.kuuuuuuUUk.', '..kuuuuUUk..', '..kuuuuUUk..', '...kuuUUk...', '....kuUk....', '.....kk.....'],
  wall: [
    '.kk......kk.', '.bk......bk.', '.bbbbbbbbbk.', '.bk......bk.', '.bk......bk.', '.bbbbbbbbbk.',
    '.bk......bk.', '.bk......bk.', '.bbbbbbbbbk.', '.bk......bk.', '.bk......bk.', '.kk......kk.'],
  gate: [
    'yyyyyyyyyyyy', 'yYkkkkkkkkYy', 'ykbbbBbbbbky', 'ykbbbBbbbbky', 'ykddddddddky', 'ykbbbBbbbbky',
    'ykbbbBbbbbky', 'ykbbbBbbbbky', 'ykddddddddky', 'ykbbbBbbbbky', 'ykbbbBbbbbky', 'ykkkkkkkkkky'],
  retreat: [
    '............', '...k........', '..kok.......', '.kooookkkkk.', 'kooooooooook', '.kooookkkook',
    '..kok....kok', '...k.....kok', '..........ok', '.....kkkkook', '.....koooook', '.....kkkkkk.'],
  formation: [
    '............', '.kk.kk.kk.kk', '.gk.gk.gk.gk', '............', '.kk.kk.kk.kk', '.sk.sk.sk.sk',
    '............', '.kk.kk.kk.kk', '.sk.sk.sk.sk', '............', '....kkkk....', '...kggggk...'],
  loose: [
    '.kk.....kk..', '.sk.....sk..', '............', '....kk......', '....sk....kk', '..........sk',
    '.kk.........', '.sk....kk...', '.......sk...', '...........', '....kk......', '....sk......'],
  shield: [
    'kkkkkkkkkkkk', 'kuUkuUkuUkuU', 'kuUkuUkuUkuU', 'kuUkuUkuUkuU', 'kkkkkkkkkkkk', 'kuUkuUkuUkuU',
    'kuUkuUkuUkuU', 'kuUkuUkuUkuU', 'kkkkkkkkkkkk', '............', '..ww..ww....', '...w...w....'],
  wedge: [
    '.....kk.....', '.....gk.....', '....kk.kk...', '....sk.sk...', '...kk.kk.kk.', '...sk.sk.sk.',
    '..kk.kk.kk.k', '..sk.sk.sk.s', '............', '.....kk.....', '....kook....', '...ko..ok...'],
  column: [
    '....kk.kk...', '....gk.gk...', '....kk.kk...', '....sk.sk...', '....kk.kk...', '....sk.sk...',
    '....kk.kk...', '....sk.sk...', '....kk.kk...', '....sk.sk...', '...k.....k..', '....kkkkk...'],
  crew: [
    '.....kkkk...', '....kddddk..', '....kddddk..', '.....kkbk...', '.......bk...', '.......bk...',
    '.......bk...', '.......bk...', '.......bk...', '.......bk...', '.......bk...', '.......kk...'],
  catapult: [
    '.......yy...', '......kyyk..', '.....kbk....', '....kbk.....', '...kbk......', '..kbkk......',
    '.kbk.bk.....', 'kkkkkbkkkkk.', 'kbbbbbbbbbk.', '.kBk....kBk.', '.kkk....kkk.', '............'],
  ram: [
    '..kkkkkkkk..', '.kbbbbbbbbk.', 'kbBbBbBbBbbk', 'kkkkkkkkkkkk', '.kbbbbbbbbkd', '.kbbbbbbbbsd',
    '.kbbbbbbbbkd', '.kkkkkkkkkk.', '.kBk....kBk.', '.kkk....kkk.', '............', '............'],
  tower: [
    '.k.k.k.k.k..', '.kkkkkkkkk..', '.kbbbbbbbk..', '.kbkkbbkbk..', '.kbbbbbbbk..', '.kbBBBBBbk..',
    '.kbbbbbbbk..', '.kbkkbbkbk..', '.kbbbbbbbk..', '.kbBBBBBbk..', '.kkkkkkkkk..', '.kBk...kBk..'],
  mantlet: [
    '............', '.kkkkkkkkk..', '.kbBbBbBbk..', '.kbBbBbBbk..', '.kddddddddk.', '.kbBbBbBbk..',
    '.kbBbBbBbk..', '.kddddddddk.', '.kbBbBbBbk..', '.kkkkkkkkk..', '.kBk...kBk..', '.kkk...kkk..'],
  wagon: [
    '............', '..yy.yy.....', '.yyYyyYy....', 'kkkkkkkkkk..', 'kbbbbbbbbk.b', 'kbbbbbbbbkbb',
    'kkkkkkkkkkbb', '.kBk..kBk.b.', '.kkk..kkk...', '............', '............', '............'],
  flag: [
    '.kk.........', '.kgkkkkkk...', '.kgrrrrrrk..', '.kgrrwwrrrk.', '.kgrrwwrrk..', '.kgrrrrrrk..',
    '.kgkkkkkk...', '.kg.........', '.kg.........', '.kg.........', '.kg.........', 'kkkk........'],
  horn: [
    '............', '..........kk', '........kkgk', '......kkgggk', '..kkkkgggggk', '.kGGggggggGk',
    '.kGGgggggGGk', '..kkkkGGGGGk', '......kkGGGk', '........kkGk', '..........kk', '............'],
  volley: [
    'w.....w.....', '.s.....s....', '..s.....s...', '...s.....s..', '....d.....d.', '.....k.....k',
    'w...........', '.s....w.....', '..s....s....', '...d....s...', '....k....d..', '..........k.'],
  charge: [
    '............', '...kk.......', '..kook......', '..kooook....', '...kooooook.', '....kooooook',
    '...kooooook.', '..kooook....', '..kook......', '...kk.......', '............', '............'],
  rally: [
    '....kkkk....', '...kggggk...', '..kgwwwwgk..', '.kgw.gg.wgk.', '.kgw.gg.wgk.', '.kgwggggwgk.',
    '.kgw.gg.wgk.', '.kgw....wgk.', '..kgwwwwgk..', '...kggggk...', '....kkkk....', '............'],
  hero: [
    '............', '.g...g...g..', '.gk.kgk.kg..', '.ggkgggkgg..', '.gggggggggk.', '.gGGGGGGGgk.',
    '.kkkkkkkkkk.', '............', '...kpppk....', '...kpppk....', '...krrrk....', '..krrrrrk...'],
  stone: [
    '............', '....kkkk....', '..kkyyyykk..', '.kyyyyyyyYk.', '.kyywyyyyYk.', 'kyyyyyyyyYYk',
    'kyyyyyyyyYYk', '.kyyyyyyYYk.', '.kYyyyyYYYk.', '..kkYYYYkk..', '....kkkk....', '............'],
  pause: [
    '............', '..kkk..kkk..', '..kwk..kwk..', '..kwk..kwk..', '..kwk..kwk..', '..kwk..kwk..',
    '..kwk..kwk..', '..kwk..kwk..', '..kwk..kwk..', '..kkk..kkk..', '............', '............'],
  eye: [
    '............', '............', '....kkkk....', '..kkwwwwkk..', '.kwwwkkwwwk.', 'kwwwkuukwwwk',
    'kwwwkuukwwwk', '.kwwwkkwwwk.', '..kkwwwwkk..', '....kkkk....', '............', '............'],
  storm: [
    '.....k......', '....kok.....', '...koook....', '..koooook...', '.kkkoookkk..', '...kooook...',
    '...kooook...', '...kooook...', '...kooook...', '.kk.kkkk.kk.', '.bbbbbbbbbb.', '.bBbBbBbBbB.'],
  sword: null
};
I.sword = I.attack;
const cache = {};
CR.icon = function (name) {
  if (cache[name]) return cache[name];
  const m = I[name] || I.flag;
  if (typeof document === 'undefined') return '';
  const c = document.createElement('canvas'); c.width = 12; c.height = 12;
  const x = c.getContext('2d');
  for (let y = 0; y < 12; y++) for (let i = 0; i < 12; i++) { const ch = (m[y] || '')[i]; if (ch && ch !== '.' && C[ch]) { x.fillStyle = C[ch]; x.fillRect(i, y, 1, 1); } }
  return (cache[name] = c.toDataURL());
};
CR.iconImg = function (name, scale) { return `<img class="pxi" style="width:${12 * (scale || 2)}px;height:${12 * (scale || 2)}px" src="${CR.icon(name)}" alt="">`; };
})(typeof window !== 'undefined' ? window : globalThis);
