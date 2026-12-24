using System;
using System.Collections.Generic;
using Dalamud.Interface.Textures.TextureWraps;

namespace PetoDex;

internal static class DeckArt
{
    private static readonly Dictionary<string, IDalamudTextureWrap> textures = new();
    private static readonly Dictionary<string, Pending> pending = new();

    private sealed record Pending(byte[] Pixels, int Width, int Height);

    public static bool TryGet(string? key, out IDalamudTextureWrap? texture, out int width, out int height)
    {
        texture = null;
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(key) || !textures.TryGetValue(key, out var found))
            return false;

        texture = found;
        width = found.Width;
        height = found.Height;
        return width > 0 && height > 0;
    }

    public static void Queue(string key, byte[] pixels, int width, int height)
    {
        pending[key] = new Pending(pixels, width, height);
    }

    public static void Upload(Func<byte[], int, int, IDalamudTextureWrap> create)
    {
        foreach (var pair in pending)
        {
            if (textures.ContainsKey(pair.Key))
                continue;

            textures[pair.Key] = create(pair.Value.Pixels, pair.Value.Width, pair.Value.Height);
        }

        pending.Clear();
    }

    public static void Clear()
    {
        foreach (var texture in textures.Values)
            texture.Dispose();
        textures.Clear();
        pending.Clear();
    }
}
