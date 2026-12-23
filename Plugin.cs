using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PetoDex.V1;

namespace PetoDex;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/petodex";

    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static IDalamudPluginInterface Interface { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;

    private readonly Companion api = new(localDemo: false);
    private readonly CancellationTokenSource lifetime = new();
    private readonly CardFonts fonts;
    private readonly string mapPath;
    private readonly string dexPath;
    private readonly HashSet<string> favorites = [];
    private readonly HashSet<string> seen = [];
    private readonly List<Deck.Card> deckCards = [];
    private readonly Dictionary<string, GalleryFace> gallery = [];
    private readonly Dictionary<string, Task<(JsonElement Card, byte[]? Pixels, int Width, int Height)>> cardFetches = [];
    private bool galleryLoading;
    private long listRevision = -1;
    private string listCacheTag = "";
    private bool cacheVerified;
    private bool syncing;
    private bool wasDisplaying;
    private DateTimeOffset lastRevisionCheck;
    private string? deckId;
    private string deckOwner = "";
    private bool deckLoading;
    private string? openFacetId;
    private bool facetBack;
    private readonly List<Companion.Summary> cards = [];
    private readonly List<MapEntry> maps = [];
    private readonly object gate = new();

    private bool windowOpen = true;
    private bool collectionOpen;
    private bool cardOpen;
    private bool cardBack;
    private bool connectionsOpen;
    private bool altsOpen;
    private int viewingAlt = -1;
    private readonly List<AltFace> alts = [];
    private bool flipping;
    private bool flipSwapped;
    private bool flipTarget;
    private float flipTime;
    private float burst;
    private Vector2 tilt;
    private Vector2 dragLean;
    private Vector2 previousWindowPos;
    private bool hasPreviousWindowPos;
    private float hoverLift;
    private bool cardHover;
    private Vector2 cardPos;
    private Vector2 flipAnchor;
    private bool restoreCardPos;
    private bool opening;
    private bool placeCard;
    private float openTime;
    private Vector2 restPos;
    private Vector2 openFrom;
    private Vector3? openWorld;
    private ulong openObjectId;
    private string code = "";
    private string status = "Not paired.";
    private string? token;
    private string? selectedId;
    private string? openCardId;
    private JsonElement? openCard;
    private byte[]? portraitPixels;
    private int portraitWidth;
    private int portraitHeight;
    private IDalamudTextureWrap? portrait;
    private byte[]? sealPixels;
    private int sealWidth;
    private int sealHeight;
    private IDalamudTextureWrap? seal;
    private bool busy;
    private DateTimeOffset retryAfter;

    public Plugin()
    {
        fonts = new CardFonts(Interface.UiBuilder.FontAtlas);
        LoadSeal();
        mapPath = Path.Combine(Interface.ConfigDirectory.FullName, "maps.json");
        dexPath = Path.Combine(Interface.ConfigDirectory.FullName, "dex.json");
        LoadMaps();
        LoadDex();
        token = TokenStore.Load();
        if (!api.AcceptsToken(token))
        {
            if (!string.IsNullOrEmpty(token))
                TokenStore.Clear();
            token = null;
        }

        if (!string.IsNullOrEmpty(token))
        {
            status = "Paired. Loading cards…";
            _ = Framework.RunOnFrameworkThread(() => { _ = RefreshAsync(); });
        }

        Commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open PetoDex cards.",
        });
        ContextMenu.OnMenuOpened += OnMenuOpened;
        Interface.UiBuilder.Draw += OnDraw;
        Interface.UiBuilder.OpenMainUi += OpenMainUi;
        Interface.UiBuilder.OpenConfigUi += OpenConfigUi;
        Chat.Print("PetoDex: /petodex opens the cards.");
    }

    public void Dispose()
    {
        lifetime.Cancel();
        ContextMenu.OnMenuOpened -= OnMenuOpened;
        Interface.UiBuilder.Draw -= OnDraw;
        Interface.UiBuilder.OpenMainUi -= OpenMainUi;
        Interface.UiBuilder.OpenConfigUi -= OpenConfigUi;
        Commands.RemoveHandler(CommandName);
        portrait?.Dispose();
        ClearAlts();
        seal?.Dispose();
        fonts.Dispose();
        api.Dispose();
        lifetime.Dispose();
    }

    private void OnCommand(string command, string args) => windowOpen = !windowOpen;

    private void OpenMainUi() => windowOpen = true;

    private void OpenConfigUi()
    {
        windowOpen = true;
        CompanionUi.OpenOptions();
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        try
        {
            if (token == null || args.MenuType != ContextMenuType.Default)
                return;
            if (args.Target is not MenuTargetDefault target)
                return;
            if (!TryMenuPlayer(target, out var name, out var world, out var position, out var objectId))
                return;

            var mapped = maps.FirstOrDefault(entry => entry.Key == Key(name, world));
            if (mapped == null)
                return;

            args.AddMenuItem(new MenuItem
            {
                Name = "View card",
                PrefixChar = 'P',
                OnClicked = _ => OpenFromCharacter(mapped.CardId, position, objectId),
            });
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PetoDex context menu failed.");
        }
    }

    private void OnDraw()
    {
        try
        {
            UploadImages();
            if (windowOpen)
                DrawWindow();
            if (collectionOpen)
                DrawCollection();
            if (collectionOpen && cacheVerified && !galleryLoading && token != null && !Waiting() && GalleryIncomplete())
                _ = LoadGalleryAsync();
            if (cardOpen)
                DrawCard();
            TickSync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PetoDex draw failed.");
        }
    }

    private void DrawWindow()
    {
        Companion.Summary[] list;
        lock (gate)
            list = cards.ToArray();

        var bindings = maps
            .Select(entry => new CompanionUi.Binding(entry.Name, entry.World, entry.CardId, NameOf(entry.CardId)))
            .ToArray();

        CompanionUi.Draw(
            ref windowOpen,
            fonts,
            seal,
            status,
            token != null,
            Blocked(),
            ref code,
            cacheVerified ? list : [],
            selectedId,
            bindings,
            TargetLabel(),
            selectedId == null ? "" : NameOf(selectedId),
            () =>
            {
                if (!Blocked())
                    _ = PairAsync();
            },
            () =>
            {
                if (!Blocked())
                    _ = RefreshAsync();
            },
            Disconnect,
            id => selectedId = id,
            id =>
            {
                selectedId = id;
                OpenFromScreen(id);
            },
            BindSelected,
            ClearTarget,
            Unbind,
            favorites,
            seen,
            ToggleFavorite,
            () => collectionOpen = true);
    }

    private void DrawCollection()
    {
        Companion.Summary[] list;
        lock (gate)
            list = cards.ToArray();

        GalleryFace[] faces;
        lock (gate)
            faces = gallery.Values.ToArray();

        JsonElement? profile = null;
        lock (gate)
        {
            if (deckId != null && openCardId == deckId)
                profile = openCard;
        }

        CollectionBook.Draw(
            ref collectionOpen,
            fonts,
            seal,
            cacheVerified ? list : [],
            cacheVerified ? faces : [],
            new CompanionUi.DeckView(deckId, deckOwner, deckCards, deckLoading),
            profile,
            portrait,
            portraitWidth,
            portraitHeight,
            Blocked(),
            id =>
            {
                if (!Blocked())
                    _ = OpenDeckAsync(id);
            },
            OpenFromScreen,
            OpenFacet);
    }

    private void DrawCard()
    {
        if (opening)
        {
            DrawOpening();
            if (opening)
                return;
        }

        if (placeCard)
        {
            var landed = WindowPosFor(restPos);
            ImGui.SetNextWindowPos(landed, ImGuiCond.Always);
            cardPos = landed;
            hasPreviousWindowPos = false;
            placeCard = false;
        }
        else if (restoreCardPos)
        {
            ImGui.SetNextWindowPos(flipAnchor, ImGuiCond.Always);
            cardPos = flipAnchor;
            hasPreviousWindowPos = false;
            restoreCardPos = false;
        }

        var delta = ImGui.GetIO().DeltaTime;
        burst = Math.Max(0f, burst - delta * 1.6f);
        var pinch = 1f;
        if (flipping)
        {
            flipTime += delta;
            var p = Math.Clamp(flipTime / 0.56f, 0f, 1f);
            pinch = p < 0.5f ? 1f - p * 2f : (p - 0.5f) * 2f;
            pinch = Math.Max(0.04f, pinch);
            if (p >= 0.5f && !flipSwapped)
            {
                cardBack = flipTarget;
                flipSwapped = true;
            }

            if (p >= 1f)
            {
                flipping = false;
                restoreCardPos = true;
            }

            var width = CardFace.Width * pinch;
            ImGui.SetNextWindowPos(new Vector2(flipAnchor.X + (CardFace.Width - width) * 0.5f, flipAnchor.Y), ImGuiCond.Always);
            ImGui.SetNextWindowSize(WindowSize(width), ImGuiCond.Always);
        }
        else
        {
            ImGui.SetNextWindowSize(WindowSize(CardFace.Width), ImGuiCond.Always);
        }
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var open = ImGui.Begin(
            "PetoDex card",
            ref cardOpen,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground);
        ImGui.PopStyleVar(2);
        if (!open)
        {
            ImGui.End();
            return;
        }

        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            cardOpen = false;
            connectionsOpen = false;
            altsOpen = false;
            ImGui.End();
            return;
        }

        JsonElement? card;
        lock (gate)
            card = openCard;

        if (!cacheVerified || card == null)
        {
            ImGui.SetCursorPos(new Vector2(16, 16));
            ImGui.TextUnformatted(cacheVerified ? "Loading…" : "Checking PetoDex…");
            ImGui.End();
            return;
        }

        if (openFacetId != null)
        {
            DrawFacetCard(card.Value);
            return;
        }

        if (!flipping)
            cardPos = ImGui.GetWindowPos();
        var faceWidth = CardFace.Width * pinch;
        var visual = VisualOrigin(cardPos);
        UpdateTilt(delta, faceWidth, visual, flipping);

        if (!flipping)
            CardFace.DrawShadow(ImGui.GetBackgroundDrawList(), visual, tilt, hoverLift);

        ImGui.SetCursorScreenPos(visual);
        var alt = viewingAlt >= 0 && viewingAlt < alts.Count ? alts[viewingAlt] : null;
        if (cardBack)
            CardFace.DrawBack(card.Value, fonts, tilt, pinch, !connectionsOpen && !altsOpen);
        else
        {
            CardFace.DrawFront(
                ImGui.GetWindowDrawList(),
                visual,
                pinch,
                1f,
                tilt,
                card.Value,
                alt?.Texture ?? portrait,
                alt?.Texture == null ? portraitWidth : alt.Width,
                alt?.Texture == null ? portraitHeight : alt.Height,
                seal,
                fonts,
                alt?.Name,
                BoundFooter());
            ImGui.Dummy(new Vector2(faceWidth, CardFace.Height));
        }

            CardFace.DrawEffects(
            ImGui.GetWindowDrawList(),
            visual,
            faceWidth,
            CardFace.Height,
            tilt,
            (float)ImGui.GetTime(),
            cardHover,
            burst);

        if (!flipping)
        {
            var faceTilt = tilt;
            if (CardFace.DrawTurn(visual, faceWidth, cardBack, faceTilt))
            {
                flipping = true;
                flipTime = 0f;
                flipSwapped = false;
                flipTarget = !cardBack;
                flipAnchor = cardPos;
                burst = 1f;
                connectionsOpen = false;
                altsOpen = false;
            }

            if (CardFace.DrawClose(visual, faceTilt))
            {
                cardOpen = false;
                connectionsOpen = false;
                altsOpen = false;
            }

            DrawCardSteps(visual, faceTilt);
            if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
                StepCard(-1);
            if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.RightArrow))
                StepCard(1);

            if (alts.Count > 0 && CardFace.DrawAlts(visual, alts.Count, altsOpen || viewingAlt >= 0, faceTilt))
            {
                altsOpen = !altsOpen;
                connectionsOpen = false;
                if (altsOpen)
                    cardBack = true;
            }

            if (cardBack)
            {
                if (connectionsOpen)
                    DrawCardLinks(visual, faceTilt);
                if (altsOpen)
                    DrawCardAlts(visual, faceTilt);

                if (CardFace.DrawLinks(visual, connectionsOpen, faceTilt))
                {
                    connectionsOpen = !connectionsOpen;
                    altsOpen = false;
                }
            }
        }

        ImGui.End();
    }

    private void UpdateTilt(float delta, float width, Vector2 visual, bool flippingNow)
    {
        var mouse = ImGui.GetMousePos();
        var restVisual = cardPos + new Vector2(CardFace.EdgePad, CardFace.EdgePad + CardFace.LiftRoom);
        var hoverLocal = mouse - restVisual;
        cardHover = hoverLocal.X >= 0f && hoverLocal.Y >= 0f && hoverLocal.X <= width && hoverLocal.Y <= CardFace.Height;
        var local = mouse - visual;
        var velocity = Vector2.Zero;
        if (hasPreviousWindowPos && delta > 0f)
            velocity = (cardPos - previousWindowPos) / delta;
        previousWindowPos = cardPos;
        hasPreviousWindowPos = true;

        var dragging = !flippingNow
            && ImGui.IsMouseDown(ImGuiMouseButton.Left)
            && (ImGui.IsWindowHovered() || ImGui.IsWindowFocused());
        var dragTarget = dragging
            ? new Vector2(
                Math.Clamp(velocity.X * 0.0022f, -0.55f, 0.55f),
                Math.Clamp(velocity.Y * 0.0014f, -0.28f, 0.28f))
            : Vector2.Zero;
        var dragBlend = 1f - MathF.Exp(-delta * (dragging ? 9f : 7f));
        dragLean = Vector2.Lerp(dragLean, dragTarget, dragBlend);

        Vector2 target;
        if (flippingNow)
            target = Vector2.Zero;
        else if (cardHover)
            target = new Vector2(
                Math.Clamp((local.X / Math.Max(width, 1f) * 2f - 1f) * 0.38f, -0.38f, 0.38f),
                Math.Clamp((local.Y / CardFace.Height * 2f - 1f) * 0.28f, -0.28f, 0.28f));
        else
        {
            var time = (float)ImGui.GetTime();
            target = new Vector2(MathF.Sin(time * 0.65f) * 0.07f, MathF.Cos(time * 0.52f) * 0.045f);
        }

        target += flippingNow ? Vector2.Zero : dragLean;
        target = new Vector2(Math.Clamp(target.X, -0.55f, 0.55f), Math.Clamp(target.Y, -0.42f, 0.42f));
        var blend = 1f - MathF.Exp(-delta * (cardHover ? 10f : 4.5f));
        tilt = Vector2.Lerp(tilt, target, blend);

        var liftTarget = cardHover && !flippingNow ? CardFace.LiftRoom : 0f;
        var liftBlend = 1f - MathF.Exp(-delta * 9f);
        hoverLift = hoverLift + (liftTarget - hoverLift) * liftBlend;
    }

    private static Vector2 WindowPosFor(Vector2 visualTopLeft)
    {
        return visualTopLeft - new Vector2(CardFace.EdgePad, CardFace.EdgePad + CardFace.LiftRoom);
    }

    private Vector2 VisualOrigin(Vector2 windowPos)
    {
        return windowPos + new Vector2(CardFace.EdgePad, CardFace.EdgePad + CardFace.LiftRoom - hoverLift);
    }

    private static Vector2 WindowSize(float faceWidth)
    {
        return new Vector2(faceWidth + CardFace.EdgePad * 2f, CardFace.Height + CardFace.LiftRoom + CardFace.EdgePad * 2f);
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.35f;
        const float c3 = c1 + 1f;
        return 1f + c3 * MathF.Pow(t - 1f, 3f) + c1 * MathF.Pow(t - 1f, 2f);
    }

    private void DrawOpening()
    {
        JsonElement? card;
        lock (gate)
            card = openCard;

        if (!cacheVerified || card == null)
            return;

        openTime += ImGui.GetIO().DeltaTime;
        var duration = 0.66f;
        var u = Math.Clamp(openTime / duration, 0f, 1f);
        var eased = EaseOutBack(u);
        var scale = Math.Clamp(0.16f + 0.84f * eased, 0.08f, 1.08f);
        var along = Math.Clamp(eased, 0f, 1f);

        var from = CurrentOpenFrom();
        var start = from - new Vector2(CardFace.Width, CardFace.Height) * 0.06f;
        var pos = Vector2.Lerp(start, restPos, eased);
        pos.Y -= MathF.Sin(along * MathF.PI) * 22f;

        CardFace.DrawFront(
            ImGui.GetForegroundDrawList(),
            pos,
            scale,
            scale,
            Vector2.Zero,
            card.Value,
            portrait,
            portraitWidth,
            portraitHeight,
            seal,
            fonts);
        CardFace.DrawEffects(
            ImGui.GetForegroundDrawList(),
            pos,
            CardFace.Width * scale,
            CardFace.Height * scale,
            Vector2.Zero,
            (float)ImGui.GetTime(),
            true,
            0f);

        if (u < 1f)
            return;

        opening = false;
        placeCard = true;
    }

    private Vector2 CurrentOpenFrom()
    {
        if (openWorld != null)
        {
            var world = openWorld.Value;
            if (openObjectId != 0 && Objects.SearchById(openObjectId) is IGameObject live)
                world = live.Position;

            world.Y += 1.4f;
            if (GameGui.WorldToScreen(world, out var screen))
                return screen;
        }

        return openFrom;
    }

    private void OpenFromCharacter(string cardId, Vector3 position, ulong objectId)
    {
        openWorld = position;
        openObjectId = objectId;
        openFrom = ScreenOf(position);
        BeginOpen(cardId);
    }

    private void OpenFromScreen(string cardId)
    {
        var view = ImGui.GetMainViewport();
        openWorld = null;
        openObjectId = 0;
        openFrom = view.Pos + view.Size * 0.5f;
        BeginOpen(cardId);
    }

    private void BeginOpen(string cardId)
    {
        if (Waiting())
        {
            status = WaitStatus();
            return;
        }

        var view = ImGui.GetMainViewport();
        restPos = view.Pos + (view.Size - new Vector2(CardFace.Width, CardFace.Height)) * 0.5f;
        opening = true;
        openTime = 0f;
        openFacetId = null;
        cardBack = false;
        flipping = false;
        connectionsOpen = false;
        altsOpen = false;
        viewingAlt = -1;
        CardFace.ResetBack();
        burst = 1f;
        tilt = Vector2.Zero;
        dragLean = Vector2.Zero;
        hoverLift = 0f;
        cardHover = false;
        hasPreviousWindowPos = false;
        cardOpen = true;
        placeCard = false;
        _ = OpenCardAsync(cardId);
    }

    private Vector2 ScreenOf(Vector3 position)
    {
        position.Y += 1.4f;
        return GameGui.WorldToScreen(position, out var screen)
            ? screen
            : ImGui.GetMainViewport().Pos + ImGui.GetMainViewport().Size * 0.5f;
    }

    private bool TryMenuPlayer(MenuTargetDefault target, out string name, out string world, out Vector3 position, out ulong objectId)
    {
        name = "";
        world = "";
        position = default;
        objectId = 0;

        var player = target.TargetObject as IPlayerCharacter;
        if (player == null && target.TargetObjectId != 0)
            player = Objects.SearchById(target.TargetObjectId) as IPlayerCharacter;

        if (player == null)
        {
            name = target.TargetName ?? "";
            world = target.TargetHomeWorld.ValueNullable?.Name.ToString() ?? "";
            if (name.Length == 0 || world.Length == 0)
                return false;

            foreach (var obj in Objects)
            {
                if (obj is not IPlayerCharacter other)
                    continue;
                if (other.Name.ToString() != name)
                    continue;
                if ((other.HomeWorld.ValueNullable?.Name.ToString() ?? "") != world)
                    continue;
                player = other;
                break;
            }
        }

        if (player != null)
        {
            name = player.Name.ToString();
            world = player.HomeWorld.ValueNullable?.Name.ToString() ?? "";
            position = player.Position;
            objectId = player.GameObjectId;
            return name.Length > 0 && world.Length > 0;
        }

        return name.Length > 0 && world.Length > 0;
    }

    private void UploadImages()
    {
        byte[]? pixels;
        int width;
        int height;
        lock (gate)
        {
            pixels = portraitPixels;
            width = portraitWidth;
            height = portraitHeight;
        }

        if (pixels != null && portrait == null)
        {
            var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(width, height);
            portrait = Textures.CreateFromRaw(spec, pixels, "PetoDex portrait");
        }

        foreach (var alt in alts)
        {
            if (alt.Pixels != null && alt.Texture == null && alt.Width > 0 && alt.Height > 0)
            {
                var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(alt.Width, alt.Height);
                alt.Texture = Textures.CreateFromRaw(spec, alt.Pixels, "PetoDex alt");
            }
        }

        if (sealPixels != null && seal == null)
        {
            var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(sealWidth, sealHeight);
            seal = Textures.CreateFromRaw(spec, sealPixels, "PetoDex mark");
        }

        GalleryFace[] faces;
        lock (gate)
            faces = gallery.Values.ToArray();
        foreach (var face in faces)
        {
            if (face.Pixels != null && face.Texture == null && face.Width > 0 && face.Height > 0)
            {
                var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(face.Width, face.Height);
                var created = Textures.CreateFromRaw(spec, face.Pixels, "PetoDex gallery");
                lock (gate)
                {
                    if (gallery.TryGetValue(face.Id, out var current) && ReferenceEquals(current, face) && face.Texture == null)
                        face.Texture = created;
                    else
                        created.Dispose();
                }
            }
        }
    }

    private bool GalleryIncomplete()
    {
        lock (gate)
        {
            foreach (var card in cards)
            {
                if (!string.IsNullOrWhiteSpace(card.Id) && !gallery.ContainsKey(card.Id))
                    return true;
            }
        }

        return false;
    }

    private async Task LoadGalleryAsync()
    {
        if (galleryLoading || token == null)
            return;

        galleryLoading = true;
        var current = token;
        try
        {
            Companion.Summary[] list;
            lock (gate)
                list = cards.ToArray();

            var missing = new List<string>();
            foreach (var summary in list)
            {
                var id = summary.Id;
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                lock (gate)
                {
                    if (!gallery.ContainsKey(id))
                        missing.Add(id);
                }
            }

            using var slots = new SemaphoreSlim(4);
            var tasks = new List<Task>(missing.Count);
            foreach (var id in missing)
                tasks.Add(LoadGalleryCardAsync(current, id, slots));
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() => HandleFailure(ex));
        }
        finally
        {
            galleryLoading = false;
        }
    }

    private async Task LoadGalleryCardAsync(string current, string id, SemaphoreSlim slots)
    {
        await slots.WaitAsync(lifetime.Token);
        try
        {
            if (token != current || Waiting())
                return;

            lock (gate)
            {
                if (gallery.ContainsKey(id))
                    return;
            }

            var fetched = await FetchCardAsync(current, id);
            var card = fetched.Card;
            var pixels = fetched.Pixels;
            var width = fetched.Width;
            var height = fetched.Height;
            await OnFramework(() =>
            {
                if (token != current)
                    return;
                lock (gate)
                {
                    if (gallery.ContainsKey(id))
                        return;
                    gallery[id] = new GalleryFace
                    {
                        Id = id,
                        Card = card,
                        Pixels = pixels,
                        Width = width,
                        Height = height,
                    };
                }
            });
        }
        finally
        {
            slots.Release();
        }
    }

    private void RememberCard(string id, JsonElement card, byte[]? pixels, int width, int height)
    {
        var name = "";
        if (card.TryGetProperty("displayName", out var display) && display.ValueKind == JsonValueKind.String)
            name = display.GetString()?.Trim() ?? "";

        lock (gate)
        {
            if (gallery.TryGetValue(id, out var previous))
                previous.Texture?.Dispose();

            gallery[id] = new GalleryFace
            {
                Id = id,
                Card = card,
                Pixels = pixels,
                Width = width,
                Height = height,
            };

            if (name.Length > 0)
            {
                for (var i = 0; i < cards.Count; i++)
                {
                    if (cards[i].Id == id)
                    {
                        cards[i] = cards[i] with { DisplayName = name };
                        break;
                    }
                }
            }
        }

        if (deckId == id)
        {
            if (name.Length > 0)
                deckOwner = name;
            deckCards.Clear();
            deckCards.AddRange(Deck.Build(card));
        }
    }

    private async Task<(JsonElement Card, byte[]? Pixels, int Width, int Height)> FetchCardAsync(string token, string id)
    {
        Task<(JsonElement Card, byte[]? Pixels, int Width, int Height)> pending;
        lock (gate)
        {
            if (cardFetches.TryGetValue(id, out var existing))
            {
                pending = existing;
            }
            else if (gallery.TryGetValue(id, out var face))
            {
                return (face.Card, face.Pixels, face.Width, face.Height);
            }
            else
            {
                pending = FetchCardCoreAsync(token, id);
                cardFetches[id] = pending;
            }
        }

        try
        {
            return await pending;
        }
        finally
        {
            lock (gate)
            {
                if (cardFetches.TryGetValue(id, out var current) && current == pending)
                    cardFetches.Remove(id);
            }
        }
    }

    private async Task<(JsonElement Card, byte[]? Pixels, int Width, int Height)> FetchCardCoreAsync(string token, string id)
    {
        try
        {
            var profile = await api.GetCardAsync(token, id, lifetime.Token);
            if (profile.Card.ValueKind != JsonValueKind.Object)
                throw new JsonException();

            byte[]? pixels = null;
            var width = 0;
            var height = 0;
            if (profile.Card.TryGetProperty("portrait", out var portraitValue) && portraitValue.ValueKind == JsonValueKind.String)
                Portrait.TryDecode(portraitValue.GetString(), out pixels, out width, out height);

            return (profile.Card.Clone(), pixels, width, height);
        }
        catch
        {
            throw;
        }
    }

    private async Task RefreshCachedCardAsync(string id)
    {
        if (token == null || Waiting())
            return;

        lock (gate)
        {
            if (gallery.ContainsKey(id) && !cardFetches.ContainsKey(id))
                return;
        }

        var current = token;
        try
        {
            var fetched = await FetchCardAsync(current, id);
            var loadedAlts = ReadAlts(fetched.Card);
            await OnFramework(() =>
            {
                if (token != current)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    return;
                }

                RememberCard(id, fetched.Card, fetched.Pixels, fetched.Width, fetched.Height);
                if (openCardId != id)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    return;
                }

                ClearAlts();
                alts.AddRange(loadedAlts);
                lock (gate)
                {
                    openCard = fetched.Card;
                    portraitPixels = fetched.Pixels;
                    portraitWidth = fetched.Width;
                    portraitHeight = fetched.Height;
                }

                portrait?.Dispose();
                portrait = null;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() => HandleFailure(ex));
        }
    }

    private bool TryCachedCard(string id, out JsonElement card, out byte[]? pixels, out int width, out int height)
    {
        lock (gate)
        {
            if (gallery.TryGetValue(id, out var face))
            {
                card = face.Card;
                pixels = face.Pixels;
                width = face.Width;
                height = face.Height;
                return true;
            }
        }

        card = default;
        pixels = null;
        width = 0;
        height = 0;
        return false;
    }

    private void ClearGallery()
    {
        lock (gate)
        {
            foreach (var face in gallery.Values)
                face.Texture?.Dispose();
            gallery.Clear();
            cardFetches.Clear();
        }
    }

    private void PruneGallery()
    {
        lock (gate)
        {
            var keep = new HashSet<string>();
            foreach (var card in cards)
            {
                if (!string.IsNullOrWhiteSpace(card.Id))
                    keep.Add(card.Id);
            }

            var drop = new List<string>();
            foreach (var id in gallery.Keys)
            {
                if (!keep.Contains(id))
                    drop.Add(id);
            }

            foreach (var id in drop)
            {
                gallery[id].Texture?.Dispose();
                gallery.Remove(id);
            }
        }
    }

    private void LoadSeal()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PetoDex.seal.webp");
            if (stream == null)
                return;

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            if (Portrait.TryDecodeBytes(memory.ToArray(), out var pixels, out var width, out var height))
            {
                CleanSeal(pixels);
                sealPixels = pixels;
                sealWidth = width;
                sealHeight = height;
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not load the PetoDex mark.");
        }
    }

    private async Task PairAsync()
    {
        if (Blocked())
            return;

        busy = true;
        status = "Pairing…";
        await OnFramework(() =>
        {
            busy = true;
            status = "Pairing…";
        });
        try
        {
            var grant = await api.PairAsync(code, lifetime.Token);
            var saved = false;
            await OnFramework(() =>
            {
                token = grant.Token;
                code = "";
                saved = TokenStore.Save(grant.Token);
                if (!saved)
                    Log.Warning("PetoDex could not store the pairing. Windows error {Error}.", TokenStore.LastError());
            });
            await RefreshAsync();
            if (!saved)
            {
                await OnFramework(() =>
                {
                    if (token == grant.Token)
                        status = "Paired for this session. Windows did not save the login.";
                });
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                NoteRetry(ex);
                status = Friendly(ex);
            });
            if (ex is HttpRequestException http)
                Log.Warning("PetoDex pairing failed. {Kind} {Status}.", ex.GetType().Name, http.StatusCode?.ToString() ?? "none");
            else
                Log.Warning("PetoDex pairing failed. {Kind}.", ex.GetType().Name);
        }
        finally
        {
            await OnFramework(() => busy = false);
        }
    }

    private async Task RefreshAsync()
    {
        if (token == null || busy)
            return;

        if (Waiting())
        {
            await OnFramework(() => status = WaitStatus());
            return;
        }

        busy = true;
        await OnFramework(() => busy = true);
        var current = token;
        try
        {
            var list = await api.ListAsync(current, lifetime.Token);
            await OnFramework(() =>
            {
                if (token != current)
                    return;

                lock (gate)
                {
                    cards.Clear();
                    cards.AddRange(Sanitize(list.Cards));
                }

                var tag = list.CacheTag ?? "";
                var changed = listRevision != list.Revision || listCacheTag != tag;
                listRevision = list.Revision;
                listCacheTag = tag;
                cacheVerified = true;
                lastRevisionCheck = DateTimeOffset.UtcNow;
                if (changed)
                {
                    ClearGallery();
                    if (cardOpen)
                    {
                        lock (gate)
                        {
                            openCard = null;
                            portraitPixels = null;
                        }
                    }
                }
                else
                {
                    PruneGallery();
                }

                status = cards.Count == 0 ? "Paired. No cards are available." : "Paired. " + cards.Count + " cards.";
                if (changed && cardOpen && openCardId != null)
                    _ = OpenCardAsync(openCardId);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (!(ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests))
                    cacheVerified = false;
                HandleFailure(ex);
            });
        }
        finally
        {
            await OnFramework(() => busy = false);
        }
    }

    private void TickSync()
    {
        var displaying = windowOpen || collectionOpen || cardOpen;
        if (token == null || !displaying || syncing || busy || Waiting())
        {
            wasDisplaying = displaying && token != null;
            return;
        }

        var due = !wasDisplaying || DateTimeOffset.UtcNow - lastRevisionCheck >= TimeSpan.FromSeconds(60);
        wasDisplaying = true;
        if (!due)
            return;
        if (listRevision < 0)
            _ = RefreshAsync();
        else
            _ = SyncAsync();
    }

    private async Task SyncAsync()
    {
        if (syncing || token == null || Waiting())
            return;

        syncing = true;
        var current = token;
        lastRevisionCheck = DateTimeOffset.UtcNow;
        try
        {
            var state = await api.RevisionAsync(current, lifetime.Token);
            var tag = state.CacheTag ?? "";
            var changed = false;
            await OnFramework(() =>
            {
                if (token != current)
                    return;
                changed = listRevision != state.Revision || listCacheTag != tag;
                if (!changed)
                    cacheVerified = true;
            });

            if (changed && token == current)
                await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (token != current)
                    return;
                if (!(ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests))
                    cacheVerified = false;
                HandleFailure(ex);
            });
        }
        finally
        {
            syncing = false;
        }
    }

    private async Task OpenDeckAsync(string id)
    {
        if (token == null)
            return;

        if (Waiting())
        {
            status = WaitStatus();
            return;
        }

        deckId = id;
        deckOwner = NameOf(id);
        deckLoading = true;
        deckCards.Clear();

        var current = token;
        try
        {
            JsonElement card;
            byte[]? pixels;
            var width = 0;
            var height = 0;
            if (!TryCachedCard(id, out card, out pixels, out width, out height))
            {
                var fetched = await FetchCardAsync(current, id);
                card = fetched.Card;
                pixels = fetched.Pixels;
                width = fetched.Width;
                height = fetched.Height;
            }

            var built = Deck.Build(card);
            var loadedAlts = ReadAlts(card);
            await OnFramework(() =>
            {
                if (token != current || deckId != id)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    return;
                }

                ClearAlts();
                alts.AddRange(loadedAlts);
                viewingAlt = -1;
                deckCards.Clear();
                deckCards.AddRange(built);
                deckLoading = false;
                if (cardOpen && openCardId != id)
                {
                    cardOpen = false;
                    openFacetId = null;
                }

                MarkSeen(id);
                RememberCard(id, card, pixels, width, height);
                lock (gate)
                {
                    openCardId = id;
                    openCard = card;
                    portraitPixels = pixels;
                    portraitWidth = width;
                    portraitHeight = height;
                }

                portrait?.Dispose();
                portrait = null;
            });
        }
        catch (OperationCanceledException)
        {
            deckLoading = false;
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                deckLoading = false;
                deckCards.Clear();
                HandleFailure(ex);
            });
        }
    }

    private void OpenFacet(string facetId)
    {
        if (deckId == null || openCard == null)
            return;

        var facet = deckCards.Find(card => card.Id == facetId);
        if (facet == null || facet.General)
            return;

        openFacetId = facet.Id;
        facetBack = false;
        openCardId = deckId;
        cardBack = false;
        flipping = false;
        connectionsOpen = false;
        altsOpen = false;
        opening = false;
        placeCard = true;
        cardOpen = true;
        CardFace.ResetBack();
        var view = ImGui.GetMainViewport();
        restPos = view.Pos + (view.Size - new Vector2(CardFace.Width, CardFace.Height)) * 0.5f;
        _ = RefreshCachedCardAsync(deckId);
    }

    private void DrawFacetCard(JsonElement card)
    {
        var facet = deckCards.Find(item => item.Id == openFacetId);
        if (facet == null)
        {
            cardOpen = false;
            openFacetId = null;
            ImGui.End();
            return;
        }

        if (!flipping)
            cardPos = ImGui.GetWindowPos();
        var visual = VisualOrigin(cardPos);
        UpdateTilt(ImGui.GetIO().DeltaTime, CardFace.Width, visual, false);
        CardFace.DrawShadow(ImGui.GetBackgroundDrawList(), visual, tilt, hoverLift);
        ImGui.SetCursorScreenPos(visual);
        if (facetBack)
            DeckCard.DrawBack(ImGui.GetWindowDrawList(), visual, 1f, seal, fonts);
        else
            DeckCard.DrawFront(
                ImGui.GetWindowDrawList(),
                visual,
                1f,
                DeckCard.FromDeck(facet, deckOwner),
                portrait,
                portraitWidth,
                portraitHeight,
                fonts);
        ImGui.Dummy(new Vector2(CardFace.Width, CardFace.Height));
        ImGui.SetCursorScreenPos(visual + new Vector2(18f, CardFace.Height + 8f));
        if (ImGui.InvisibleButton("##facet-turn", new Vector2(72f, 24f)))
            facetBack = !facetBack;
        ImGui.GetWindowDrawList().AddText(visual + new Vector2(22f, CardFace.Height + 10f), ImGui.GetColorU32(new Vector4(0.95f, 0.78f, 0.53f, 1f)), facetBack ? "Front" : "Turn");

        if (CardFace.DrawClose(visual, tilt))
        {
            cardOpen = false;
            openFacetId = null;
        }

        if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
            StepFacet(-1);
        if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.RightArrow))
            StepFacet(1);

        ImGui.End();
    }

    private void StepFacet(int direction)
    {
        if (deckCards.Count == 0 || openFacetId == null)
            return;

        var index = deckCards.FindIndex(card => card.Id == openFacetId);
        if (index < 0)
            index = 0;

        for (var step = 1; step <= deckCards.Count; step++)
        {
            var next = deckCards[(index + direction * step + deckCards.Count * 4) % deckCards.Count];
            if (next.General)
                continue;
            openFacetId = next.Id;
            facetBack = false;
            CardFace.ResetBack();
            return;
        }
    }

    private async Task OpenCardAsync(string id)
    {
        if (token == null)
            return;

        if (Waiting())
        {
            status = WaitStatus();
            cardOpen = false;
            opening = false;
            return;
        }

        openCardId = id;
        cardBack = false;
        lock (gate)
        {
            openCard = null;
            portraitPixels = null;
        }

        portrait?.Dispose();
        portrait = null;
        ClearAlts();

        var current = token;
        try
        {
            var reused = false;
            lock (gate)
                reused = gallery.ContainsKey(id) && !cardFetches.ContainsKey(id);

            var fetched = await FetchCardAsync(current, id);
            var card = fetched.Card;
            var pixels = fetched.Pixels;
            var width = fetched.Width;
            var height = fetched.Height;
            var loadedAlts = ReadAlts(card);
            await OnFramework(() =>
            {
                if (token != current || openCardId != id)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    return;
                }

                if (!reused)
                    RememberCard(id, card, pixels, width, height);
                ClearAlts();
                alts.AddRange(loadedAlts);
                viewingAlt = -1;
                MarkSeen(id);
                lock (gate)
                {
                    openCard = card;
                    portraitPixels = pixels;
                    portraitWidth = width;
                    portraitHeight = height;
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                HandleFailure(ex);
                cardOpen = false;
                opening = false;
            });
        }
    }

    private void BindSelected()
    {
        if (selectedId == null)
        {
            Chat.Print("PetoDex: pick a card first.");
            return;
        }

        if (!TryTarget(out var name, out var world))
        {
            Chat.Print("PetoDex: target a player first.");
            return;
        }

        maps.RemoveAll(entry => entry.Key == Key(name, world));
        maps.Add(new MapEntry(name, world, selectedId));
        SaveMaps();
        Chat.Print("PetoDex: bound " + name + " to " + NameOf(selectedId) + ".");
    }

    private void DrawCardLinks(Vector2 visual, Vector2 tilt)
    {
        var rows = maps.Where(entry => entry.CardId == openCardId).ToArray();
        ImGui.SetCursorScreenPos(CardFace.OnCard(visual, CardFace.Width, tilt, 22f, 84f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.23f, 0.18f, 0.27f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.32f, 0.25f, 0.36f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.41f, 0.31f, 0.23f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
        using (fonts.Ui.Push())
        {
            ImGui.BeginChild("##card-links", new Vector2(CardFace.Width - 44f, CardFace.Height - 168f), false, ImGuiWindowFlags.NoBackground);
            try
            {
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.91f, 0.78f, 0.53f, 1f));
                ImGui.TextUnformatted("Connections");
                ImGui.PopStyleColor();
                ImGui.Spacing();

                if (rows.Length == 0)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.85f, 0.82f, 0.78f, 1f));
                    ImGui.TextWrapped("No characters are bound to this card.");
                    ImGui.PopStyleColor();
                }

                for (var i = 0; i < rows.Length; i++)
                {
                    var entry = rows[i];
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.96f, 0.94f, 0.90f, 1f));
                    ImGui.TextUnformatted(entry.Name);
                    ImGui.PopStyleColor();
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.75f, 0.67f, 0.73f, 1f));
                    ImGui.TextUnformatted(entry.World);
                    ImGui.PopStyleColor();
                    if (ImGui.SmallButton("Remove##card-link-" + i))
                        Unbind(entry.Name, entry.World);
                    ImGui.Spacing();
                }
            }
            finally
            {
                ImGui.EndChild();
            }
        }

        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
    }

    private void DrawCardSteps(Vector2 visual, Vector2 tilt)
    {
        var draw = ImGui.GetWindowDrawList();
        var left = CardFace.OnCard(visual, CardFace.Width, tilt, 8f, CardFace.Height * 0.42f);
        var right = CardFace.OnCard(visual, CardFace.Width, tilt, CardFace.Width - 28f, CardFace.Height * 0.42f);
        draw.AddText(left, 0xFFF2C888, "‹");
        draw.AddText(right, 0xFFF2C888, "›");
        ImGui.SetCursorScreenPos(left - new Vector2(4f, 6f));
        if (ImGui.InvisibleButton("##prev-card", new Vector2(22f, 28f)))
            StepCard(-1);
        ImGui.SetCursorScreenPos(right - new Vector2(4f, 6f));
        if (ImGui.InvisibleButton("##next-card", new Vector2(22f, 28f)))
            StepCard(1);
    }

    private void StepCard(int direction)
    {
        Companion.Summary[] list;
        lock (gate)
            list = cards.ToArray();
        if (list.Length == 0 || openCardId == null)
            return;

        var index = Array.FindIndex(list, card => card.Id == openCardId);
        if (index < 0)
            index = 0;
        var next = list[(index + direction + list.Length) % list.Length];
        if (next.Id == null || next.Id == openCardId)
            return;

        selectedId = next.Id;
        OpenFromScreen(next.Id);
    }

    private string? BoundFooter()
    {
        if (openCardId == null)
            return null;

        var names = maps.Where(entry => entry.CardId == openCardId).Select(entry => entry.Name).Take(3).ToArray();
        if (names.Length == 0)
            return null;
        var extra = maps.Count(entry => entry.CardId == openCardId) - names.Length;
        var text = "Bound  " + string.Join(", ", names);
        return extra > 0 ? text + " +" + extra : text;
    }

    private void ToggleFavorite(string id)
    {
        if (!favorites.Add(id))
            favorites.Remove(id);
        SaveDex();
    }

    private void MarkSeen(string id)
    {
        if (!seen.Add(id))
            return;
        SaveDex();
    }

    private void LoadDex()
    {
        try
        {
            if (!File.Exists(dexPath))
                return;

            var saved = JsonSerializer.Deserialize<DexState>(File.ReadAllText(dexPath));
            if (saved == null)
                return;

            favorites.Clear();
            seen.Clear();
            foreach (var id in saved.Favorites ?? [])
                if (!string.IsNullOrWhiteSpace(id))
                    favorites.Add(id);
            foreach (var id in saved.Seen ?? [])
                if (!string.IsNullOrWhiteSpace(id))
                    seen.Add(id);
            foreach (var id in saved.Collected ?? [])
                if (!string.IsNullOrWhiteSpace(id))
                    seen.Add(id);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read PetoDex collection.");
        }
    }

    private void SaveDex()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dexPath)!);
            File.WriteAllText(dexPath, JsonSerializer.Serialize(new DexState(favorites.ToArray(), seen.ToArray())));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not save PetoDex collection.");
        }
    }

    private void DrawCardAlts(Vector2 visual, Vector2 tilt)
    {
        ImGui.SetCursorScreenPos(CardFace.OnCard(visual, CardFace.Width, tilt, 22f, 84f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.23f, 0.18f, 0.27f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.32f, 0.25f, 0.36f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.41f, 0.31f, 0.23f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
        using (fonts.Ui.Push())
        {
            ImGui.BeginChild("##card-alts", new Vector2(CardFace.Width - 44f, CardFace.Height - 168f), false, ImGuiWindowFlags.NoBackground);
            try
            {
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.91f, 0.78f, 0.53f, 1f));
                ImGui.TextUnformatted("Alternate characters");
                ImGui.PopStyleColor();
                ImGui.Spacing();

                if (ImGui.SmallButton(viewingAlt < 0 ? "Main character" : "Show main character"))
                {
                    viewingAlt = -1;
                    altsOpen = false;
                    cardBack = false;
                }

                ImGui.Spacing();
                for (var i = 0; i < alts.Count; i++)
                {
                    var alt = alts[i];
                    if (alt.Texture != null)
                    {
                        ImGui.Image(alt.Texture.Handle, new Vector2(42f, 42f));
                        ImGui.SameLine();
                    }

                    ImGui.BeginGroup();
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.96f, 0.94f, 0.90f, 1f));
                    ImGui.TextUnformatted(alt.Name);
                    ImGui.PopStyleColor();
                    if (ImGui.SmallButton((viewingAlt == i ? "Showing" : "Show") + "##alt-" + i))
                    {
                        viewingAlt = i;
                        altsOpen = false;
                        cardBack = false;
                    }

                    ImGui.EndGroup();
                    ImGui.Spacing();
                }
            }
            finally
            {
                ImGui.EndChild();
            }
        }

        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
    }

    private static List<AltFace> ReadAlts(JsonElement card)
    {
        var loaded = new List<AltFace>();
        if (!card.TryGetProperty("alts", out var list) || list.ValueKind != JsonValueKind.Array)
            return loaded;

        foreach (var item in list.EnumerateArray())
        {
            if (loaded.Count >= 8)
                break;
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            var name = item.TryGetProperty("name", out var nameValue) && nameValue.ValueKind == JsonValueKind.String
                ? nameValue.GetString()?.Trim() ?? ""
                : "";
            if (name.Length == 0)
                continue;
            if (name.Length > 80)
                name = name[..80];

            byte[]? pixels = null;
            var width = 0;
            var height = 0;
            if (item.TryGetProperty("portrait", out var portraitValue) && portraitValue.ValueKind == JsonValueKind.String)
                Portrait.TryDecode(portraitValue.GetString(), out pixels, out width, out height);

            loaded.Add(new AltFace
            {
                Name = name,
                Pixels = pixels,
                Width = width,
                Height = height,
            });
        }

        return loaded;
    }

    private void ClearAlts()
    {
        foreach (var alt in alts)
            alt.Texture?.Dispose();
        alts.Clear();
        viewingAlt = -1;
    }

    private void Unbind(string name, string world)
    {
        maps.RemoveAll(entry => entry.Key == Key(name, world));
        SaveMaps();
    }

    private void ClearTarget()
    {
        if (!TryTarget(out var name, out var world))
        {
            Chat.Print("PetoDex: target a player first.");
            return;
        }

        maps.RemoveAll(entry => entry.Key == Key(name, world));
        SaveMaps();
        Chat.Print("PetoDex: cleared " + name + ".");
    }

    private void Disconnect()
    {
        token = null;
        TokenStore.Clear();
        selectedId = null;
        openCardId = null;
        connectionsOpen = false;
        lock (gate)
        {
            cards.Clear();
            openCard = null;
            portraitPixels = null;
        }

        portrait?.Dispose();
        portrait = null;
        ClearAlts();
        ClearGallery();
        listRevision = -1;
        listCacheTag = "";
        cacheVerified = false;
        lastRevisionCheck = default;
        wasDisplaying = false;
        deckCards.Clear();
        deckId = null;
        deckOwner = "";
        deckLoading = false;
        openFacetId = null;
        collectionOpen = false;
        cardOpen = false;
        opening = false;
        altsOpen = false;
        viewingAlt = -1;
        status = "Not paired.";
    }

    private void HandleFailure(Exception ex)
    {
        NoteRetry(ex);
        if (ex is HttpRequestException http && http.StatusCode == HttpStatusCode.Unauthorized)
        {
            Disconnect();
            status = "PetoDex access expired. Pair again.";
            return;
        }

        if (ex is HttpRequestException missing && missing.StatusCode == HttpStatusCode.NotFound)
        {
            status = "That card is gone. Refresh the list.";
            return;
        }

        status = Friendly(ex);
        Log.Warning("PetoDex request failed.");
    }

    private static string Friendly(Exception ex)
    {
        if (ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests)
            return "PetoDex asked us to wait a minute.";
        if (ex is HttpRequestException refused && refused.StatusCode == HttpStatusCode.Unauthorized)
            return "That pairing code was expired, already used, or replaced.";
        if (ex is HttpRequestException refusedRequest && refusedRequest.StatusCode != null)
            return "PetoDex refused that request.";
        if (ex is HttpRequestException)
            return "Could not reach PetoDex.";
        if (ex is ArgumentException)
            return "That pairing code is not in the expected form.";
        if (ex is JsonException)
            return "PetoDex sent a reply we could not read.";
        if (ex is InvalidOperationException)
            return "Windows did not save the PetoDex login.";
        return "PetoDex request failed.";
    }

    private bool Blocked() => busy || Waiting();

    private bool Waiting() => DateTimeOffset.UtcNow < retryAfter;

    private string WaitStatus() => "PetoDex asked us to wait a minute.";

    private void NoteRetry(Exception ex)
    {
        if (ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests)
            retryAfter = DateTimeOffset.UtcNow.AddMinutes(1);
    }

    private async Task OnFramework(Action action)
    {
        if (lifetime.IsCancellationRequested || Framework.IsFrameworkUnloading)
            return;

        if (Framework.IsInFrameworkUpdateThread)
        {
            action();
            return;
        }

        await Framework.RunOnFrameworkThread(() =>
        {
            if (!lifetime.IsCancellationRequested)
                action();
        });
    }

    private static List<Companion.Summary> Sanitize(List<Companion.Summary>? source)
    {
        var clean = new List<Companion.Summary>();
        if (source == null)
            return clean;

        foreach (var card in source)
        {
            if (card == null || string.IsNullOrWhiteSpace(card.Id))
                continue;

            var name = string.IsNullOrWhiteSpace(card.DisplayName) ? card.Id : card.DisplayName;
            clean.Add(new Companion.Summary(card.Id, name));
        }

        return clean;
    }

    private string TargetLabel()
    {
        return TryTarget(out var name, out var world) ? name + " @ " + world : "";
    }

    private static bool TryTarget(out string name, out string world)
    {
        name = "";
        world = "";
        if (Targets.Target is not IPlayerCharacter player)
            return false;

        name = player.Name.ToString();
        world = player.HomeWorld.ValueNullable?.Name.ToString() ?? "";
        return name.Length > 0 && world.Length > 0;
    }

    private string NameOf(string id)
    {
        lock (gate)
            return cards.FirstOrDefault(card => card.Id == id)?.DisplayName ?? id;
    }

    private static string Key(string name, string world) => name.Trim() + "@" + world.Trim();

    private static void CleanSeal(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var peak = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            var alpha = pixels[i + 3];
            if (alpha < 28 || (alpha < 90 && peak < 36))
            {
                pixels[i] = 0;
                pixels[i + 1] = 0;
                pixels[i + 2] = 0;
                pixels[i + 3] = 0;
                continue;
            }

            pixels[i + 3] = (byte)Math.Min(255, (int)(alpha * 1.2f + 10f));
        }
    }

    private void LoadMaps()
    {
        try
        {
            if (!File.Exists(mapPath))
                return;

            var saved = JsonSerializer.Deserialize<List<MapEntry>>(File.ReadAllText(mapPath));
            if (saved == null)
                return;

            maps.Clear();
            maps.AddRange(saved.Where(entry => entry.Name.Length > 0 && entry.World.Length > 0 && entry.CardId.Length > 0));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read PetoDex mappings.");
        }
    }

    private void SaveMaps()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(mapPath)!);
            File.WriteAllText(mapPath, JsonSerializer.Serialize(maps));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not save PetoDex mappings.");
        }
    }

    private sealed record DexState(string[] Favorites, string[] Seen, string[]? Collected = null);

    internal sealed class GalleryFace
    {
        public string Id { get; init; } = "";
        public JsonElement Card { get; init; }
        public byte[]? Pixels { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public IDalamudTextureWrap? Texture { get; set; }
    }

    private sealed class AltFace
    {
        public string Name { get; init; } = "";
        public byte[]? Pixels { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public IDalamudTextureWrap? Texture { get; set; }
    }

    private sealed record MapEntry(string Name, string World, string CardId)
    {
        public string Key => Plugin.Key(Name, World);
    }
}
