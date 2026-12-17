using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Scenes;

/// <summary>
/// The colours of the card scenes (UI v2 wave 4, <c>shared/scenes.css</c>): the eighteen base tones of the active style
/// (<see cref="Tok.Scene"/>, <c>theme.json colors.scene</c>) and the shades mixed from them exactly as the mockups' <c>color-mix</c>
/// does, one per palette character of <see cref="Px"/> ('K' outline, 'h' hair, 's' skin, 'c' cloth, 'w' wood, 'i' iron, 't' stone,
/// 'e' ember, 'g' glow, 'x' white, 'y' accent, 'f' floor, 'n' leaf, 'm' smoke, 'q' sky, 'z' night, 'r' roof, 'b' canvas…), plus the
/// named tones the gradients use.
/// </summary>
public sealed class ScenePalette
{
    private readonly Dictionary<char, Color> _chars = [];
    private readonly Dictionary<string, Color> _named = new(StringComparer.Ordinal);

    /// <summary>The palette of the style in use now.</summary>
    public static ScenePalette Active() => new(Tok.Scene);

    /// <summary>The palette of <paramref name="tones"/>.</summary>
    public ScenePalette(SceneColors tones)
    {
        ArgumentNullException.ThrowIfNull(tones);
        Color bgt = Tok.Of(tones.BgTop);
        Color bgb = Tok.Of(tones.BgBottom);
        Color floor = Tok.Of(tones.Floor);
        Color wood = Tok.Of(tones.Wood);
        Color woodd = Tok.Of(tones.WoodDark);
        Color iron = Tok.Of(tones.Iron);
        Color ironl = Tok.Of(tones.IronLight);
        Color stone = Tok.Of(tones.Stone);
        Color ember = Tok.Of(tones.Ember);
        Color glow = Tok.Of(tones.Glow);
        Color skin = Tok.Of(tones.Skin);
        Color cloth = Tok.Of(tones.Cloth);
        Color cloth2 = Tok.Of(tones.Cloth2);
        Color accent = Tok.Of(tones.Accent);
        Color line = Tok.Of(tones.Line);
        Color leaf = Tok.Of(tones.Leaf);
        Color skyt = Tok.Of(tones.Sky);
        Color night = Tok.Of(tones.Night);
        Color skyb = Mix(skyt, .72f, glow);
        Color roof = Mix(ember, .38f, woodd);

        Put('K', line);
        Put('h', Mix(woodd, .58f, ember));
        Put('s', skin);
        Put('S', Mix(skin, .72f, woodd));
        Put('c', cloth);
        Put('C', Mix(cloth, .62f, line));
        Put('a', cloth2);
        Put('A', Mix(cloth2, .64f, line));
        Put('w', wood);
        Put('W', woodd);
        Put('v', Mix(wood, .68f, glow));
        Put('i', iron);
        Put('I', Mix(iron, .58f, line));
        Put('l', ironl);
        Put('t', stone);
        Put('j', Mix(stone, .80f, line));
        Put('T', Mix(stone, .55f, line));
        Put('u', Mix(stone, .72f, ironl));
        Put('e', ember);
        Put('E', Mix(ember, .45f, line));
        Put('g', glow);
        Put('x', Mix(glow, .45f, ironl));
        Put('y', accent);
        Put('Y', Mix(accent, .66f, woodd));
        Put('f', floor);
        Put('F', Mix(floor, .66f, line));
        Put('H', Mix(floor, .82f, glow));
        Put('n', leaf);
        Put('N', Mix(leaf, .62f, line));
        Put('L', Mix(leaf, .72f, glow));
        Put('m', Mix(stone, .55f, ironl));
        Put('q', skyt);
        Put('Q', skyb);
        Put('o', bgt);
        Put('O', bgb);
        Put('z', night);
        Put('r', roof);
        Put('R', Mix(roof, .78f, glow));
        Put('b', Mix(ironl, .55f, glow));

        _named["line"] = line;
        _named["glow"] = glow;
        _named["ember"] = ember;
        _named["ironl"] = ironl;
        _named["skyt"] = skyt;
        _named["skyb"] = skyb;
        _named["night"] = night;
        _named["bgt"] = bgt;
        _named["bgb"] = bgb;
    }

    /// <summary>The colour of palette character <paramref name="c"/> (the outline's for an unknown one).</summary>
    public Color Of(char c) => _chars.TryGetValue(c, out Color color) ? color : _chars['K'];

    /// <summary>The colour of a gradient's named tone (<c>glow</c>, <c>ember</c>, <c>line</c>, <c>skyt</c>…).</summary>
    public Color Named(string name) => _named.TryGetValue(name, out Color color) ? color : _chars['K'];

    // CSS color-mix(in srgb, a p, b): a weighted p, b the rest.
    private static Color Mix(Color a, float p, Color b) => b.Lerp(a, p);

    private void Put(char c, Color color) => _chars[c] = color;
}
