using System;
using System.IO;
using Dalamud.Interface.ManagedFontAtlas;

namespace PetoDex;

internal sealed class CardFonts : IDisposable
{
    public IFontHandle Name { get; }
    public IFontHandle Body { get; }
    public IFontHandle Flavor { get; }
    public IFontHandle Ui { get; }
    public IFontHandle Kanji { get; }

    public CardFonts(IFontAtlas atlas)
    {
        Name = Load(atlas, FirstExisting(@"C:\Windows\Fonts\georgiab.ttf", @"C:\Windows\Fonts\pala.ttf"), 28, japanese: false);
        Body = Load(atlas, FirstExisting(@"C:\Windows\Fonts\georgia.ttf", @"C:\Windows\Fonts\pala.ttf"), 22, japanese: false);
        Flavor = Load(atlas, FirstExisting(@"C:\Windows\Fonts\georgiai.ttf", @"C:\Windows\Fonts\palai.ttf", @"C:\Windows\Fonts\georgia.ttf"), 22, japanese: false);
        Ui = Load(atlas, FirstExisting(@"C:\Windows\Fonts\georgia.ttf", @"C:\Windows\Fonts\pala.ttf"), 16, japanese: false);
        Kanji = Load(atlas, FirstExisting(@"C:\Windows\Fonts\YuGothM.ttc", @"C:\Windows\Fonts\malgun.ttf", @"C:\Windows\Fonts\msgothic.ttc"), 26, japanese: true);
    }

    public void Dispose()
    {
        Name.Dispose();
        Body.Dispose();
        Flavor.Dispose();
        Ui.Dispose();
        Kanji.Dispose();
    }

    private static IFontHandle Load(IFontAtlas atlas, string? path, float size, bool japanese)
    {
        return atlas.NewDelegateFontHandle(step => step.OnPreBuild(toolkit =>
        {
            if (path == null)
            {
                toolkit.AddDalamudDefaultFont(size);
                return;
            }

            var config = new SafeFontConfig { SizePx = size };
            if (japanese)
                config.GlyphRanges = Dalamud.Interface.GlyphRangesJapanese.GlyphRanges;
            toolkit.AddFontFromFile(path, config);
        }));
    }

    private static string? FirstExisting(params string[] paths)
    {
        foreach (var path in paths)
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }
}
