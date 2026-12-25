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
using PetoDex.V2;

namespace PetoDex;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/petodex";

    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static IDalamudPluginInterface Interface { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;

    private readonly CompanionV2 api = new();
    private readonly PairingClient pairing = new();
    private readonly SemaphoreSlim apiGate = new(1, 1);
    private readonly Queue<DateTimeOffset> apiCalls = [];
    private readonly CancellationTokenSource lifetime = new();
    private readonly CardFonts fonts;
    private readonly string mapPath;
    private readonly string dexPath;
    private readonly HashSet<string> favorites = [];
    private readonly HashSet<string> seen = [];
    private readonly List<Deck.Card> deckCards = [];
    private readonly Dictionary<string, GalleryFace> gallery = [];
    private readonly Dictionary<string, Task<(JsonElement Card, byte[]? Pixels, int Width, int Height)>> cardFetches = [];
    private readonly Dictionary<string, int> galleryFailures = [];
    private readonly Dictionary<string, DateTimeOffset> galleryRetryAt = [];
    private readonly HashSet<string> galleryStopped = [];
    private static readonly int[] GalleryBackoffSeconds = [5, 15, 30, 60];
    private bool galleryLoading;
    private int cacheGeneration;
    private int syncFailures;
    private bool imagesDirty = true;
    private bool portraitOwned = true;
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
    private readonly List<CompanionV2.Summary> cards = [];
    private readonly List<MapEntry> maps = [];
    private readonly object gate = new();

    private bool windowOpen = true;
    private bool collectionOpen;
    private bool duelOpen;
    private readonly DuelUi duelUi = new();
    private readonly DuelWire duelWire = new();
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
    private string? identityCardId;
    private string? pairSession;
    private string pairCode = "";
    private string pairStatus = "Not paired with another plugin.";
    private string announcedKey = "";
    private DateTimeOffset nextPairPoll;
    private bool pairBusy;
    private bool duelPolling;
    private DateTimeOffset nextDuelPoll;
    private string pairPartner = "";
    private string? openCardId;
    private JsonElement? openCard;
    private float savedZoom = 1f;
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
        LoadDeckArt();
        mapPath = Path.Combine(Interface.ConfigDirectory.FullName, "maps.json");
        dexPath = Path.Combine(Interface.ConfigDirectory.FullName, "dex.json");
        LoadMaps();
        LoadDex();
        savedZoom = CardFace.Zoom;
        token = TokenStore.Load();
        pairSession = PairStore.Load();
        if (pairSession != null && pairSession.Length != 64)
        {
            PairStore.Clear();
            pairSession = null;
        }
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
        ReleasePortrait();
        ClearAlts();
        seal?.Dispose();
        DeckArt.Clear();
        fonts.Dispose();
        api.Dispose();
        pairing.Dispose();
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
            if (imagesDirty)
                UploadImages();
            BindLocalIdentity();
            TickPairing();
            TickDuel();
            if (windowOpen)
                DrawWindow();
            if (collectionOpen)
                DrawCollection();
            if (duelOpen)
                duelUi.Draw(ref duelOpen, fonts, seal, duelWire, ChallengeDuel, AcceptDuel, LeaveDuel, SendDuelMove);
            if (collectionOpen && cacheVerified && !galleryLoading && token != null && !Waiting() && GalleryIncomplete())
                _ = LoadGalleryAsync();
            if (cardOpen)
                DrawCard();
            if (MathF.Abs(CardFace.Zoom - savedZoom) > 0.001f)
            {
                savedZoom = CardFace.Zoom;
                SaveDex();
            }
            TickSync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PetoDex draw failed.");
        }
    }

    private void DrawWindow()
    {
        int entries;
        lock (gate)
            entries = cacheVerified ? cards.Count : 0;

        CompanionUi.Draw(
            ref windowOpen,
            fonts,
            seal,
            status,
            token != null,
            Blocked(),
            ref code,
            entries,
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
            () => collectionOpen = true,
            () => duelOpen = true,
            IdentityLabel(),
            () =>
            {
                if (!Blocked())
                    _ = FindMyCardAsync();
            },
            pairStatus,
            pairCode,
            () =>
            {
                if (!pairBusy)
                    _ = CreatePairAsync();
            },
            code =>
            {
                if (!pairBusy)
                    _ = JoinPairAsync(code);
            },
            () =>
            {
                if (!pairBusy)
                    _ = LeavePairAsync();
            });
    }

    private void DrawCollection()
    {
        CompanionV2.Summary[] list;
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
            JsonElement? openingCard;
            lock (gate)
                openingCard = openCard;
            if (cacheVerified && openingCard != null)
            {
                DrawOpening();
                if (opening)
                    return;
            }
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

            var width = CardFace.DrawWidth * pinch;
            ImGui.SetNextWindowPos(new Vector2(flipAnchor.X + (CardFace.DrawWidth - width) * 0.5f, flipAnchor.Y), ImGuiCond.Always);
            ImGui.SetNextWindowSize(WindowSize(width), ImGuiCond.Always);
        }
        else
        {
            ImGui.SetNextWindowSize(WindowSize(CardFace.DrawWidth), ImGuiCond.Always);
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

        try
        {
        ImGui.SetWindowFontScale(CardFace.FontBoost);
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
            CardFace.ApplyWheelZoom();

        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            cardOpen = false;
            connectionsOpen = false;
            altsOpen = false;
            return;
        }

        JsonElement? card;
        lock (gate)
            card = openCard;

        if (!cacheVerified || card == null)
        {
            ImGui.SetCursorPos(new Vector2(16, 16));
            ImGui.TextUnformatted(cacheVerified ? "Loading…" : "Checking PetoDex…");
            return;
        }

        if (openFacetId != null)
        {
            DrawFacetCard(card.Value);
            return;
        }

        if (!flipping)
            cardPos = ImGui.GetWindowPos();
        var ui = CardFace.UiScale;
        var faceWidth = CardFace.DrawWidth * pinch;
        var visual = VisualOrigin(cardPos);
        UpdateTilt(delta, faceWidth, visual, flipping);

        if (!flipping)
            CardFace.DrawShadow(ImGui.GetBackgroundDrawList(), visual, tilt, hoverLift);

        ImGui.SetCursorScreenPos(visual);
        var alt = viewingAlt >= 0 && viewingAlt < alts.Count ? alts[viewingAlt] : null;
        if (cardBack)
            CardFace.DrawBack(card.Value, fonts, tilt, pinch * ui, !connectionsOpen && !altsOpen, ui);
        else
        {
            CardFace.DrawFront(
                ImGui.GetWindowDrawList(),
                visual,
                pinch * ui,
                ui,
                tilt,
                card.Value,
                alt?.Texture ?? portrait,
                alt?.Texture == null ? portraitWidth : alt.Width,
                alt?.Texture == null ? portraitHeight : alt.Height,
                seal,
                fonts,
                alt?.Name,
                BoundFooter());
            ImGui.Dummy(new Vector2(faceWidth, CardFace.DrawHeight));
        }

            CardFace.DrawEffects(
            ImGui.GetWindowDrawList(),
            visual,
            faceWidth,
            CardFace.DrawHeight,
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
        }
        finally
        {
            ImGui.End();
        }
    }

    private void UpdateTilt(float delta, float width, Vector2 visual, bool flippingNow)
    {
        var mouse = ImGui.GetMousePos();
        var restVisual = cardPos + new Vector2(CardFace.DrawPad, CardFace.DrawPad + CardFace.DrawLift);
        var hoverLocal = mouse - restVisual;
        cardHover = hoverLocal.X >= 0f && hoverLocal.Y >= 0f && hoverLocal.X <= width && hoverLocal.Y <= CardFace.DrawHeight;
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
                Math.Clamp((local.Y / CardFace.DrawHeight * 2f - 1f) * 0.28f, -0.28f, 0.28f));
        else
        {
            var time = (float)ImGui.GetTime();
            target = new Vector2(MathF.Sin(time * 0.65f) * 0.07f, MathF.Cos(time * 0.52f) * 0.045f);
        }

        target += flippingNow ? Vector2.Zero : dragLean;
        target = new Vector2(Math.Clamp(target.X, -0.55f, 0.55f), Math.Clamp(target.Y, -0.42f, 0.42f));
        var blend = 1f - MathF.Exp(-delta * (cardHover ? 10f : 4.5f));
        tilt = Vector2.Lerp(tilt, target, blend);

        var liftTarget = cardHover && !flippingNow ? CardFace.DrawLift : 0f;
        var liftBlend = 1f - MathF.Exp(-delta * 9f);
        hoverLift = hoverLift + (liftTarget - hoverLift) * liftBlend;
    }

    private static Vector2 WindowPosFor(Vector2 visualTopLeft)
    {
        return visualTopLeft - new Vector2(CardFace.DrawPad, CardFace.DrawPad + CardFace.DrawLift);
    }

    private Vector2 VisualOrigin(Vector2 windowPos)
    {
        return windowPos + new Vector2(CardFace.DrawPad, CardFace.DrawPad + CardFace.DrawLift - hoverLift);
    }

    private static Vector2 WindowSize(float faceWidth)
    {
        return new Vector2(faceWidth + CardFace.DrawPad * 2f, CardFace.DrawHeight + CardFace.DrawLift + CardFace.DrawPad * 2f);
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

        if (card == null || (!cacheVerified && openCardId != DeckBook.GeneralId))
            return;

        openTime += ImGui.GetIO().DeltaTime;
        var duration = 0.66f;
        var u = Math.Clamp(openTime / duration, 0f, 1f);
        var eased = EaseOutBack(u);
        var scale = Math.Clamp(0.16f + 0.84f * eased, 0.08f, 1.08f);
        var along = Math.Clamp(eased, 0f, 1f);

        var from = CurrentOpenFrom();
        var ui = CardFace.UiScale;
        var start = from - new Vector2(CardFace.DrawWidth, CardFace.DrawHeight) * 0.06f;
        var pos = Vector2.Lerp(start, restPos, eased);
        pos.Y -= MathF.Sin(along * MathF.PI) * 22f * ui;

        if (openFacetId != null)
        {
            var facet = deckCards.Find(item => item.Id == openFacetId);
            if (facet != null)
            {
                var art = portrait;
                var artWidth = portraitWidth;
                var artHeight = portraitHeight;
                if (DeckArt.TryGet(facet.Art, out var custom, out var customWidth, out var customHeight))
                {
                    art = custom;
                    artWidth = customWidth;
                    artHeight = customHeight;
                }

                DeckCard.DrawFront(
                    ImGui.GetForegroundDrawList(),
                    pos,
                    scale * ui,
                    DeckCard.FromDeck(facet, deckOwner),
                    art,
                    artWidth,
                    artHeight,
                    fonts,
                    scale * ui);
            }
        }
        else
        {
            CardFace.DrawFront(
                ImGui.GetForegroundDrawList(),
                pos,
                scale * ui,
                scale * ui,
                Vector2.Zero,
                card.Value,
                portrait,
                portraitWidth,
                portraitHeight,
                seal,
                fonts);
        }

        CardFace.DrawEffects(
            ImGui.GetForegroundDrawList(),
            pos,
            CardFace.DrawWidth * scale,
            CardFace.DrawHeight * scale,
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
        restPos = view.Pos + (view.Size - new Vector2(CardFace.DrawWidth, CardFace.DrawHeight)) * 0.5f;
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
            portraitOwned = true;
            lock (gate)
            {
                if (ReferenceEquals(portraitPixels, pixels))
                    portraitPixels = null;
            }
        }

        foreach (var alt in alts)
        {
            if (alt.Pixels != null && alt.Texture == null && alt.Width > 0 && alt.Height > 0)
            {
                var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(alt.Width, alt.Height);
                alt.Texture = Textures.CreateFromRaw(spec, alt.Pixels, "PetoDex alt");
                alt.Pixels = null;
            }
        }

        if (sealPixels != null && seal == null)
        {
            var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(sealWidth, sealHeight);
            seal = Textures.CreateFromRaw(spec, sealPixels, "PetoDex mark");
            sealPixels = null;
        }

        DeckArt.Upload((pixels, width, height) =>
        {
            var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(width, height);
            return Textures.CreateFromRaw(spec, pixels, "PetoDex deck art");
        });

        GalleryFace[] faces;
        lock (gate)
            faces = gallery.Values.ToArray();
        var pending = portrait == null && pixels != null;
        foreach (var alt in alts)
            pending |= alt.Texture == null && alt.Width > 0 && alt.Height > 0;
        pending |= seal == null && sealPixels != null;
        foreach (var face in faces)
        {
            if (face.Pixels != null && face.Texture == null && face.Width > 0 && face.Height > 0)
            {
                var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(face.Width, face.Height);
                var created = Textures.CreateFromRaw(spec, face.Pixels, "PetoDex gallery");
                lock (gate)
                {
                    if (gallery.TryGetValue(face.Id, out var current) && ReferenceEquals(current, face) && face.Texture == null)
                    {
                        face.Texture = created;
                        face.Pixels = null;
                    }
                    else
                    {
                        created.Dispose();
                    }
                }
            }

            pending |= face.Texture == null && face.Pixels != null && face.Width > 0 && face.Height > 0;

            if (face.PortraitPixels != null && face.PortraitTexture == null && face.PortraitWidth > 0 && face.PortraitHeight > 0)
            {
                var spec = Dalamud.Interface.Textures.RawImageSpecification.Bgra32(face.PortraitWidth, face.PortraitHeight);
                var created = Textures.CreateFromRaw(spec, face.PortraitPixels, "PetoDex portrait cache");
                lock (gate)
                {
                    if (gallery.TryGetValue(face.Id, out var current) && ReferenceEquals(current, face) && face.PortraitTexture == null)
                    {
                        face.PortraitTexture = created;
                        face.PortraitPixels = null;
                    }
                    else
                    {
                        created.Dispose();
                    }
                }
            }

            pending |= face.PortraitTexture == null && face.PortraitPixels != null && face.PortraitWidth > 0 && face.PortraitHeight > 0;
        }

        imagesDirty = pending;
    }

    private bool GalleryIncomplete()
    {
        lock (gate)
        {
            foreach (var card in cards)
            {
                if (string.IsNullOrWhiteSpace(card.Id) || galleryStopped.Contains(card.Id))
                    continue;
                if (galleryRetryAt.TryGetValue(card.Id, out var retryAt) && DateTimeOffset.UtcNow < retryAt)
                    continue;
                if (!gallery.TryGetValue(card.Id, out var face) || face.Card.ValueKind != JsonValueKind.Object || !face.ThumbReady)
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
        var generation = cacheGeneration;
        try
        {
            CompanionV2.Summary[] list;
            lock (gate)
                list = cards.ToArray();

            var missingProfiles = new List<string>();
            var missingThumbs = new List<string>();
            foreach (var summary in list)
            {
                var id = summary.Id;
                if (string.IsNullOrWhiteSpace(id) || !GalleryCardDue(id))
                    continue;
                lock (gate)
                {
                    if (!gallery.TryGetValue(id, out var face) || face.Card.ValueKind != JsonValueKind.Object)
                        missingProfiles.Add(id);
                    else if (!face.ThumbReady)
                        missingThumbs.Add(id);
                }
            }

            await LoadProfilesAsync(current, missingProfiles, generation);
            await LoadThumbnailsAsync(current, missingThumbs, generation);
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

    private bool GalleryCardDue(string id)
    {
        if (galleryStopped.Contains(id))
            return false;
        return !galleryRetryAt.TryGetValue(id, out var retryAt) || DateTimeOffset.UtcNow >= retryAt;
    }

    private async Task LoadGalleryCardAsync(string current, string id, int generation, SemaphoreSlim slots)
    {
        await slots.WaitAsync(lifetime.Token);
        try
        {
            if (token != current || Waiting() || generation != cacheGeneration)
                return;

            lock (gate)
            {
                if (gallery.ContainsKey(id) || !GalleryCardDue(id))
                    return;
            }

            var fetched = await FetchCardAsync(current, id);
            var card = fetched.Card;
            var pixels = fetched.Pixels;
            var width = fetched.Width;
            var height = fetched.Height;
            await OnFramework(() =>
            {
                if (token != current || generation != cacheGeneration)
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
                    galleryFailures.Remove(id);
                    galleryRetryAt.Remove(id);
                }

                imagesDirty = true;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() => NoteGalleryFailure(id, generation, ex));
        }
        finally
        {
            slots.Release();
        }
    }

    private void NoteGalleryFailure(string id, int generation, Exception ex)
    {
        if (generation != cacheGeneration)
            return;

        if (ex is HttpRequestException unauthorized && unauthorized.StatusCode == HttpStatusCode.Unauthorized)
        {
            HandleFailure(ex);
            return;
        }

        if (ex is HttpRequestException missing && missing.StatusCode == HttpStatusCode.NotFound)
        {
            galleryStopped.Add(id);
            status = "That card is gone. Refresh the list.";
            return;
        }

        if (ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests)
        {
            HandleFailure(ex);
            galleryRetryAt[id] = retryAfter;
            return;
        }

        galleryFailures.TryGetValue(id, out var failures);
        failures++;
        galleryFailures[id] = failures;
        var delay = GalleryBackoffSeconds[Math.Min(failures, GalleryBackoffSeconds.Length) - 1];
        galleryRetryAt[id] = DateTimeOffset.UtcNow.AddSeconds(delay);
        status = Friendly(ex);
        Log.Warning("PetoDex gallery card failed. Retrying in {Delay} seconds.", delay);
    }

    private void RememberCard(string id, JsonElement card, byte[]? pixels, int width, int height)
    {
        var name = "";
        if (card.TryGetProperty("displayName", out var display) && display.ValueKind == JsonValueKind.String)
            name = display.GetString()?.Trim() ?? "";

        lock (gate)
        {
            if (!gallery.TryGetValue(id, out var face))
            {
                face = new GalleryFace { Id = id };
                gallery[id] = face;
            }

            face.Card = card;
            if (pixels != null && width > 0 && height > 0)
            {
                if (!portraitOwned && ReferenceEquals(portrait, face.PortraitTexture))
                    portrait = null;
                face.PortraitTexture?.Dispose();
                face.PortraitTexture = null;
                face.PortraitPixels = pixels;
                face.PortraitWidth = width;
                face.PortraitHeight = height;
                face.PortraitReady = true;
                imagesDirty = true;
            }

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
            else if (gallery.TryGetValue(id, out var face) && face.Card.ValueKind == JsonValueKind.Object && face.PortraitReady)
            {
                return (face.Card, face.PortraitPixels, face.PortraitWidth, face.PortraitHeight);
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
            JsonElement card;
            lock (gate)
            {
                if (gallery.TryGetValue(id, out var cached) && cached.Card.ValueKind == JsonValueKind.Object)
                    card = cached.Card;
                else
                    card = default;
            }

            if (card.ValueKind != JsonValueKind.Object)
            {
                await LoadProfilesAsync(token, [id], cacheGeneration);
                lock (gate)
                {
                    if (!gallery.TryGetValue(id, out var loaded) || loaded.Card.ValueKind != JsonValueKind.Object)
                        throw new JsonException();
                    card = loaded.Card;
                }
            }

            byte[]? pixels = null;
            var width = 0;
            var height = 0;
            lock (gate)
            {
                if (gallery.TryGetValue(id, out var face) && face.PortraitReady)
                {
                    pixels = face.PortraitPixels;
                    width = face.PortraitWidth;
                    height = face.PortraitHeight;
                    return (card, pixels, width, height);
                }
            }

            var portrait = await CallAsync(() => api.PortraitAsync(token, id, listCacheTag, lifetime.Token));
            if (portrait.Entries.Length > 0
                && portrait.Entries[0].TryGetProperty("portrait", out var portraitValue)
                && portraitValue.ValueKind == JsonValueKind.String)
                Portrait.TryDecode(portraitValue.GetString(), out pixels, out width, out height);

            await OnFramework(() =>
            {
                if (token != this.token)
                    return;
                lock (gate)
                {
                    if (!gallery.TryGetValue(id, out var face))
                        return;
                    face.PortraitPixels = pixels;
                    face.PortraitWidth = width;
                    face.PortraitHeight = height;
                    face.PortraitReady = true;
                }

                imagesDirty = pixels != null;
            });

            return (card, pixels, width, height);
        }
        catch
        {
            throw;
        }
    }

    private async Task RefreshCachedCardAsync(string id)
    {
        if (id == DeckBook.GeneralId || token == null || Waiting())
            return;

        lock (gate)
        {
            if (gallery.TryGetValue(id, out var cached)
                && cached.Card.ValueKind == JsonValueKind.Object
                && cached.PortraitReady
                && !cardFetches.ContainsKey(id))
                return;
        }

        var current = token;
        var generation = cacheGeneration;
        try
        {
            var fetched = await FetchCardAsync(current, id);
            var loadedAlts = ReadAlts(fetched.Card);
            await OnFramework(() =>
            {
                if (token != current || generation != cacheGeneration)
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
                imagesDirty = true;
                ShowPortrait(id, fetched.Pixels, fetched.Width, fetched.Height);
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
            if (gallery.TryGetValue(id, out var face)
                && face.Card.ValueKind == JsonValueKind.Object
                && face.PortraitReady)
            {
                card = face.Card;
                pixels = face.PortraitPixels;
                width = face.PortraitWidth;
                height = face.PortraitHeight;
                return true;
            }
        }

        card = default;
        pixels = null;
        width = 0;
        height = 0;
        return false;
    }

    private bool TryCachedProfile(string id, out JsonElement card)
    {
        lock (gate)
        {
            if (gallery.TryGetValue(id, out var face) && face.Card.ValueKind == JsonValueKind.Object)
            {
                card = face.Card;
                return true;
            }
        }

        card = default;
        return false;
    }

    private void ReleasePortrait()
    {
        if (portraitOwned)
            portrait?.Dispose();
        portrait = null;
        portraitOwned = true;
    }

    private void ShowPortrait(string id, byte[]? pixels, int width, int height)
    {
        ReleasePortrait();
        if (pixels != null && width > 0 && height > 0)
        {
            lock (gate)
            {
                portraitPixels = pixels;
                portraitWidth = width;
                portraitHeight = height;
            }

            imagesDirty = true;
            return;
        }

        lock (gate)
        {
            if (gallery.TryGetValue(id, out var face) && face.PortraitTexture != null)
            {
                portrait = face.PortraitTexture;
                portraitOwned = false;
                portraitWidth = face.PortraitWidth;
                portraitHeight = face.PortraitHeight;
            }
        }
    }

    private async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        await apiGate.WaitAsync(lifetime.Token);
        try
        {
            while (apiCalls.Count > 0 && DateTimeOffset.UtcNow - apiCalls.Peek() >= TimeSpan.FromMinutes(1))
                apiCalls.Dequeue();
            if (apiCalls.Count >= 28)
            {
                var wait = TimeSpan.FromMinutes(1) - (DateTimeOffset.UtcNow - apiCalls.Peek()) + TimeSpan.FromMilliseconds(250);
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait, lifetime.Token);
            }

            var result = await call();
            apiCalls.Enqueue(DateTimeOffset.UtcNow);
            return result;
        }
        finally
        {
            apiGate.Release();
        }
    }

    private void ApplyDirectory(CompanionV2.Directory list)
    {
        var tagChanged = listCacheTag != list.CacheTag;
        if (tagChanged)
            cacheGeneration++;

        listRevision = list.Revision;
        listCacheTag = list.CacheTag;
        cacheVerified = true;
        lastRevisionCheck = DateTimeOffset.UtcNow;
        syncFailures = 0;

        var keep = new HashSet<string>();
        lock (gate)
        {
            cards.Clear();
            foreach (var stamp in list.Cards)
            {
                if (stamp == null || string.IsNullOrWhiteSpace(stamp.Id) || stamp.Id.Contains('/') || stamp.Id.Contains('\\'))
                    continue;

                keep.Add(stamp.Id);
                if (!gallery.TryGetValue(stamp.Id, out var face))
                {
                    face = new GalleryFace { Id = stamp.Id };
                    gallery[stamp.Id] = face;
                }

                if (face.ProfileStamp != stamp.Profile)
                {
                    face.ProfileStamp = stamp.Profile ?? "";
                    face.Card = default;
                }

                if (face.PortraitStamp != (stamp.Portrait ?? ""))
                {
                    face.PortraitStamp = stamp.Portrait ?? "";
                    face.PortraitReady = false;
                    face.PortraitPixels = null;
                    if (!portraitOwned && ReferenceEquals(portrait, face.PortraitTexture))
                        portrait = null;
                    face.PortraitTexture?.Dispose();
                    face.PortraitTexture = null;
                }

                var thumb = stamp.Thumbnail ?? "";
                if (face.ThumbStamp != thumb)
                {
                    face.ThumbStamp = thumb;
                    face.ThumbReady = thumb.Length == 0;
                    face.Pixels = null;
                    face.Texture?.Dispose();
                    face.Texture = null;
                }

                var name = face.Card.ValueKind == JsonValueKind.Object ? NameFromProfile(face.Card) : stamp.Id;
                cards.Add(new CompanionV2.Summary(stamp.Id, name));
            }
        }

        PruneGallery();
        galleryStopped.RemoveWhere(id => !keep.Contains(id));
        status = cards.Count == 0 ? "Paired. No cards are available." : "Paired. " + cards.Count + " cards.";

        if (cardOpen && openCardId != null && !keep.Contains(openCardId))
        {
            cardOpen = false;
            openFacetId = null;
        }
    }

    private async Task LoadMissingProfilesAsync(string current)
    {
        CompanionV2.Summary[] list;
        lock (gate)
            list = cards.ToArray();

        var missing = new List<string>();
        foreach (var card in list)
        {
            lock (gate)
            {
                if (!gallery.TryGetValue(card.Id, out var face) || face.Card.ValueKind != JsonValueKind.Object)
                    missing.Add(card.Id);
            }
        }

        await LoadProfilesAsync(current, missing, cacheGeneration);
    }

    private async Task LoadProfilesAsync(string current, List<string> ids, int generation)
    {
        for (var i = 0; i < ids.Count; i += 4)
        {
            if (token != current || generation != cacheGeneration || Waiting())
                return;

            var batch = ids.GetRange(i, Math.Min(4, ids.Count - i));
            var tag = listCacheTag;
            var items = await CallAsync(() => api.ProfilesAsync(current, batch, tag, lifetime.Token));
            await OnFramework(() =>
            {
                if (token != current || generation != cacheGeneration || listCacheTag != tag)
                    return;

                for (var itemIndex = 0; itemIndex < items.Entries.Length; itemIndex++)
                {
                    var item = items.Entries[itemIndex];
                    var id = ItemId(item);
                    if (id.Length == 0 && itemIndex < batch.Count)
                        id = batch[itemIndex];
                    if (id.Length == 0 || !gallery.TryGetValue(id, out var face))
                        continue;

                    face.Card = item.Clone();
                    var name = NameFromProfile(item);
                    for (var n = 0; n < cards.Count; n++)
                    {
                        if (cards[n].Id == id)
                            cards[n] = cards[n] with { DisplayName = name };
                    }
                }
            });
        }
    }

    private async Task LoadThumbnailsAsync(string current, List<string> ids, int generation)
    {
        for (var i = 0; i < ids.Count; i += 16)
        {
            if (token != current || generation != cacheGeneration || Waiting())
                return;

            var batch = ids.GetRange(i, Math.Min(16, ids.Count - i));
            var tag = listCacheTag;
            try
            {
                var items = await CallAsync(() => api.ThumbnailsAsync(current, batch, tag, lifetime.Token));
                await OnFramework(() =>
                {
                    if (token != current || generation != cacheGeneration || listCacheTag != tag)
                        return;

                    foreach (var item in items.Entries)
                    {
                        var id = ItemId(item);
                        if (id.Length == 0 || !gallery.TryGetValue(id, out var face))
                            continue;

                        byte[]? pixels = null;
                        var width = 0;
                        var height = 0;
                        if (item.TryGetProperty("thumbnail", out var thumb) && thumb.ValueKind == JsonValueKind.String)
                            Portrait.TryDecode(thumb.GetString(), out pixels, out width, out height);

                        face.Pixels = pixels;
                        face.Width = width;
                        face.Height = height;
                        face.ThumbReady = true;
                        galleryFailures.Remove(id);
                        galleryRetryAt.Remove(id);
                    }

                    imagesDirty = true;
                });
            }
            catch (Exception ex)
            {
                foreach (var id in batch)
                    await OnFramework(() => NoteGalleryFailure(id, generation, ex));
                if (ex is HttpRequestException missing && missing.StatusCode == HttpStatusCode.NotFound)
                    await RefreshAsync();
                return;
            }
        }
    }

    private static string ItemId(JsonElement item)
    {
        return item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()?.Trim() ?? ""
            : "";
    }

    private static string NameFromProfile(JsonElement card)
    {
        foreach (var field in new[] { "displayName", "name", "petName", "nickname" })
        {
            if (card.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim() ?? "";
                if (text.Length > 0)
                    return text;
            }
        }

        return "Unknown";
    }

    private void ClearGallery()
    {
        lock (gate)
        {
            foreach (var face in gallery.Values)
            {
                if (!portraitOwned && (ReferenceEquals(portrait, face.Texture) || ReferenceEquals(portrait, face.PortraitTexture)))
                    portrait = null;
                face.Texture?.Dispose();
                face.PortraitTexture?.Dispose();
            }

            gallery.Clear();
            cardFetches.Clear();
            galleryFailures.Clear();
            galleryRetryAt.Clear();
            galleryStopped.Clear();
            cacheGeneration++;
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
                gallery[id].PortraitTexture?.Dispose();
                gallery.Remove(id);
            }
        }
    }

    private void LoadDeckArt()
    {
        LoadDeckArt("cecilia-privilege", "PetoDex.cecilia-privilege.jpg");
        LoadDeckArt("cecilia-hurty-fangy", "PetoDex.cecilia-hurty-fangy.jpg");
        LoadDeckArt("cecilia-finger-snap", "PetoDex.cecilia-finger-snap.jpg");
        LoadDeckArt("cecilia-mistress-time", "PetoDex.cecilia-mistress-time.jpg");
        LoadDeckArt("cecilia-behave", "PetoDex.cecilia-behave.jpg");
        LoadDeckArt("cecilia-the-heart", "PetoDex.cecilia-the-heart.jpg");
        LoadDeckArt("cecilia-nuris-furry", "PetoDex.cecilia-nuris-furry.jpg");
        LoadDeckArt("cecilia-loyal-pet", "PetoDex.cecilia-loyal-pet.jpg");
        LoadDeckArt("cecilia-spoiled-pet", "PetoDex.cecilia-spoiled-pet.jpg");
        LoadDeckArt("cecilia-grouchy-pet", "PetoDex.cecilia-grouchy-pet.jpg");
        LoadDeckArt("shia-i-told-you-so", "PetoDex.shia-i-told-you-so.jpg");
        LoadDeckArt("shia-benevolent-micromanagement", "PetoDex.shia-benevolent-micromanagement.jpg");
        LoadDeckArt("shia-contingency-plan", "PetoDex.shia-contingency-plan.jpg");
        LoadDeckArt("shia-blonde", "PetoDex.shia-blonde.jpg");
        LoadDeckArt("shia-trashy-pet", "PetoDex.shia-trashy-pet.jpg");
        LoadDeckArt("shia-the-shank", "PetoDex.shia-the-shank.jpg");
        LoadDeckArt("shia-unleashed", "PetoDex.shia-unleashed.jpg");
        LoadDeckArt("kiku", "PetoDex.kiku.jpg");
        LoadDeckArt("kiku-apprentice", "PetoDex.kiku-apprentice.jpg");
        LoadDeckArt("kiku-ascendant", "PetoDex.kiku-ascendant.jpg");
        LoadDeckArt("kiku-first-step", "PetoDex.kiku-first-step.jpg");
        LoadDeckArt("kiku-higher-standard", "PetoDex.kiku-higher-standard.jpg");
        LoadDeckArt("kiku-outgrow", "PetoDex.kiku-outgrow.jpg");
        LoadDeckArt("kiku-earn-it", "PetoDex.kiku-earn-it.jpg");
        LoadDeckArt("kina", "PetoDex.kina.jpg");
        LoadDeckArt("kina-ive-got-it", "PetoDex.kina-ive-got-it.jpg");
        LoadDeckArt("kina-stay-close", "PetoDex.kina-stay-close.jpg");
        LoadDeckArt("kina-im-here", "PetoDex.kina-im-here.jpg");
        LoadDeckArt("kina-i-remain", "PetoDex.kina-i-remain.jpg");
        LoadDeckArt("kina-not-yet", "PetoDex.kina-not-yet.jpg");
        LoadDeckArt("kina-left-and-right", "PetoDex.kina-left-and-right.jpg");
        LoadDeckArt("kina-already", "PetoDex.kina-already.jpg");
        LoadDeckArt("kina-on-it", "PetoDex.kina-on-it.jpg");
        LoadDeckArt("kina-gobbo", "PetoDex.kina-gobbo.jpg");
        LoadDeckArt("kina-still", "PetoDex.kina-still.jpg");
        LoadDeckArt("kina-ginger", "PetoDex.kina-ginger.jpg");
        LoadDeckArt("land-sanctuary", "PetoDex.land-sanctuary.jpg");
        LoadDeckArt("land-crossroads", "PetoDex.land-crossroads.jpg");
        LoadDeckArt("land-bonfire", "PetoDex.land-bonfire.jpg");
        LoadDeckArt("land-homestead", "PetoDex.land-homestead.jpg");
        LoadDeckArt("land-estate", "PetoDex.land-estate.jpg");
        LoadDeckArt("essence-devotion", "PetoDex.essence-devotion.png");
        LoadDeckArt("essence-independence", "PetoDex.essence-independence.png");
        LoadDeckArt("essence-impulse", "PetoDex.essence-impulse.png");
        LoadDeckArt("essence-kinship", "PetoDex.essence-kinship.png");
        LoadDeckArt("essence-authority", "PetoDex.essence-authority.png");
    }

    private void LoadDeckArt(string key, string resource)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (stream == null)
                return;

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            if (!Portrait.TryDecodeBytes(memory.ToArray(), out var pixels, out var width, out var height))
                return;

            DeckArt.Queue(key, pixels, width, height);
            imagesDirty = true;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not load PetoDex deck art.");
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
                imagesDirty = true;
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
            var grant = await CallAsync(() => api.PairAsync(code, lifetime.Token));
            var saved = false;
            await OnFramework(() =>
            {
                token = grant.Token;
                code = "";
                saved = TokenStore.Save(grant.Token);
                if (!saved)
                    Log.Warning("PetoDex could not store the pairing. Windows error {Error}.", TokenStore.LastError());
            });
            await RefreshAsync(true);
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

    private async Task RefreshAsync(bool alreadyBusy = false)
    {
        if (token == null || (busy && !alreadyBusy))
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
            var list = await CallAsync(() => api.ChangesAsync(current, string.IsNullOrEmpty(listCacheTag) ? null : listCacheTag, lifetime.Token));
            if (list == null)
            {
                await OnFramework(() =>
                {
                    if (token != current)
                        return;
                    cacheVerified = true;
                    lastRevisionCheck = DateTimeOffset.UtcNow;
                });
                return;
            }

            await OnFramework(() =>
            {
                if (token != current)
                    return;
                ApplyDirectory(list);
            });

            await LoadMissingProfilesAsync(current);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (!(ex is HttpRequestException limited && limited.StatusCode == HttpStatusCode.TooManyRequests))
                {
                    cacheVerified = false;
                    NoteSyncBackoff(ex);
                }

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
            var state = await CallAsync(() => api.RevisionAsync(current, string.IsNullOrEmpty(listCacheTag) ? null : listCacheTag, lifetime.Token));
            var changed = state != null && (listRevision != state.Revision || listCacheTag != (state.CacheTag ?? ""));
            await OnFramework(() =>
            {
                if (token != current)
                    return;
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
                {
                    cacheVerified = false;
                    NoteSyncBackoff(ex);
                }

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
        if (id == DeckBook.GeneralId)
        {
            deckId = id;
            deckOwner = "General";
            deckLoading = false;
            deckCards.Clear();
            deckCards.AddRange(DeckBook.General());
            lock (gate)
            {
                openCardId = id;
                openCard = JsonDocument.Parse("{}").RootElement.Clone();
            }

            return;
        }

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
        var generation = cacheGeneration;
        try
        {
            JsonElement card;
            byte[]? pixels;
            var width = 0;
            var height = 0;
            var reused = TryCachedProfile(id, out card);
            pixels = null;
            if (reused)
            {
                lock (gate)
                {
                    if (gallery.TryGetValue(id, out var face) && face.PortraitReady)
                    {
                        pixels = face.PortraitPixels;
                        width = face.PortraitWidth;
                        height = face.PortraitHeight;
                    }
                }
            }
            else
            {
                await LoadProfilesAsync(current, [id], generation);
                if (!TryCachedProfile(id, out card))
                    throw new JsonException();
            }

            var built = Deck.Build(card);
            var loadedAlts = ReadAlts(card);
            await OnFramework(() =>
            {
                if (token != current || deckId != id)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    deckLoading = false;
                    return;
                }

                if (generation != cacheGeneration)
                {
                    foreach (var alt in loadedAlts)
                        alt.Texture?.Dispose();
                    deckLoading = false;
                    return;
                }

                ClearAlts();
                alts.AddRange(loadedAlts);
                imagesDirty = true;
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
                if (!reused)
                    RememberCard(id, card, pixels, width, height);
                lock (gate)
                {
                    openCardId = id;
                    openCard = card;
                }

                ShowPortrait(id, pixels, width, height);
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
        if (deckId == null || (openCard == null && deckId != DeckBook.GeneralId))
            return;

        var facet = deckCards.Find(card => card.Id == facetId);
        if (facet == null || facet.General)
            return;

        openFacetId = facet.Id;
        openCardId = deckId;
        cardBack = false;
        flipping = false;
        connectionsOpen = false;
        altsOpen = false;
        opening = true;
        openTime = 0f;
        placeCard = false;
        cardOpen = true;
        burst = 1f;
        tilt = Vector2.Zero;
        openWorld = null;
        openObjectId = 0;
        var view = ImGui.GetMainViewport();
        openFrom = view.Pos + view.Size * 0.5f;
        restPos = view.Pos + (view.Size - new Vector2(CardFace.DrawWidth, CardFace.DrawHeight)) * 0.5f;
        CardFace.ResetBack();
        if (deckId != DeckBook.GeneralId)
            _ = RefreshCachedCardAsync(deckId);
    }

    private void DrawFacetCard(JsonElement card)
    {
        var facet = deckCards.Find(item => item.Id == openFacetId);
        if (facet == null)
        {
            cardOpen = false;
            openFacetId = null;
            return;
        }

        if (!flipping)
            cardPos = ImGui.GetWindowPos();
        var ui = CardFace.UiScale;
        var pinch = flipping ? Math.Max(0.04f, FlipPinch()) : 1f;
        var faceWidth = CardFace.DrawWidth * pinch;
        var visual = VisualOrigin(cardPos);
        UpdateTilt(ImGui.GetIO().DeltaTime, faceWidth, visual, flipping);
        if (!flipping)
            CardFace.DrawShadow(ImGui.GetBackgroundDrawList(), visual, tilt, hoverLift);
        ImGui.SetCursorScreenPos(visual);

        var art = portrait;
        var artWidth = portraitWidth;
        var artHeight = portraitHeight;
        if (DeckArt.TryGet(facet.Art, out var custom, out var customWidth, out var customHeight))
        {
            art = custom;
            artWidth = customWidth;
            artHeight = customHeight;
        }

        if (cardBack)
            DeckCard.DrawBack(ImGui.GetWindowDrawList(), visual, faceWidth / CardFace.Width, seal, fonts, ui, tilt);
        else
        {
            DeckCard.DrawFront(
                ImGui.GetWindowDrawList(),
                visual,
                faceWidth / CardFace.Width,
                DeckCard.FromDeck(facet, deckOwner),
                art,
                artWidth,
                artHeight,
                fonts,
                ui,
                tilt);
        }

        ImGui.Dummy(new Vector2(faceWidth, CardFace.DrawHeight));
        CardFace.DrawEffects(
            ImGui.GetWindowDrawList(),
            visual,
            faceWidth,
            CardFace.DrawHeight,
            tilt,
            (float)ImGui.GetTime(),
            cardHover,
            burst);

        if (!flipping)
        {
            if (CardFace.DrawTurn(visual, faceWidth, cardBack, tilt))
            {
                flipping = true;
                flipTime = 0f;
                flipSwapped = false;
                flipTarget = !cardBack;
                flipAnchor = cardPos;
                burst = 1f;
            }

            if (CardFace.DrawClose(visual, tilt))
            {
                cardOpen = false;
                openFacetId = null;
            }

            if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
                StepFacet(-1);
            if (ImGui.IsWindowFocused() && ImGui.IsKeyPressed(ImGuiKey.RightArrow))
                StepFacet(1);
        }
    }

    private float FlipPinch()
    {
        var p = Math.Clamp(flipTime / 0.56f, 0f, 1f);
        var pinch = p < 0.5f ? 1f - p * 2f : (p - 0.5f) * 2f;
        return Math.Max(0.04f, pinch);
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
            cardBack = false;
            flipping = false;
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
        var seeded = TryCachedProfile(id, out var cachedCard);
        lock (gate)
        {
            openCard = seeded ? cachedCard : null;
            portraitPixels = null;
        }

        ReleasePortrait();
        ClearAlts();
        if (seeded)
        {
            byte[]? cachedPixels = null;
            var cachedWidth = 0;
            var cachedHeight = 0;
            lock (gate)
            {
                if (gallery.TryGetValue(id, out var face) && face.PortraitReady)
                {
                    cachedPixels = face.PortraitPixels;
                    cachedWidth = face.PortraitWidth;
                    cachedHeight = face.PortraitHeight;
                }
            }

            ShowPortrait(id, cachedPixels, cachedWidth, cachedHeight);
        }

        var current = token;
        try
        {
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

                RememberCard(id, card, pixels, width, height);
                lock (gate)
                    openCard = card;
                ClearAlts();
                alts.AddRange(loadedAlts);
                imagesDirty = true;
                viewingAlt = -1;
                MarkSeen(id);
                ShowPortrait(id, pixels, width, height);
            });
        }
        catch (OperationCanceledException)
        {
            await OnFramework(() =>
            {
                if (openCardId == id && openCard == null)
                {
                    cardOpen = false;
                    opening = false;
                }
            });
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                HandleFailure(ex);
                if (openCardId != id || openCard == null)
                {
                    cardOpen = false;
                    opening = false;
                }
            });
        }
    }

    private void DrawCardLinks(Vector2 visual, Vector2 tilt)
    {
        var rows = maps.Where(entry => entry.CardId == openCardId).ToArray();
        ImGui.SetCursorScreenPos(CardFace.OnCard(visual, CardFace.DrawWidth, tilt, 22f, 84f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.23f, 0.18f, 0.27f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.32f, 0.25f, 0.36f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.41f, 0.31f, 0.23f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
        try
        {
            using (fonts.Ui.Push())
            {
                ImGui.BeginChild("##card-links", new Vector2(CardFace.DrawWidth - 44f * CardFace.UiScale, CardFace.DrawHeight - 168f * CardFace.UiScale), false, ImGuiWindowFlags.NoBackground);
                try
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.91f, 0.78f, 0.53f, 1f));
                    try
                    {
                        ImGui.TextUnformatted("Connections");
                    }
                    finally
                    {
                        ImGui.PopStyleColor();
                    }
                    ImGui.Spacing();

                    if (rows.Length == 0)
                    {
                        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.85f, 0.82f, 0.78f, 1f));
                        try
                        {
                            ImGui.TextWrapped("No characters are bound to this card.");
                        }
                        finally
                        {
                            ImGui.PopStyleColor();
                        }
                    }

                    for (var i = 0; i < rows.Length; i++)
                    {
                        var entry = rows[i];
                        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.96f, 0.94f, 0.90f, 1f));
                        try
                        {
                            ImGui.TextUnformatted(entry.Name);
                        }
                        finally
                        {
                            ImGui.PopStyleColor();
                        }
                        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.75f, 0.67f, 0.73f, 1f));
                        try
                        {
                            ImGui.TextUnformatted(entry.World);
                        }
                        finally
                        {
                            ImGui.PopStyleColor();
                        }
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
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(4);
        }
    }

    private void DrawCardSteps(Vector2 visual, Vector2 tilt)
    {
        var draw = ImGui.GetWindowDrawList();
        var ui = CardFace.UiScale;
        var left = CardFace.OnCard(visual, CardFace.DrawWidth, tilt, 8f, CardFace.Height * 0.42f);
        var right = CardFace.OnCard(visual, CardFace.DrawWidth, tilt, CardFace.Width - 28f, CardFace.Height * 0.42f);
        draw.AddText(left, 0xFFF2C888, "‹");
        draw.AddText(right, 0xFFF2C888, "›");
        ImGui.SetCursorScreenPos(left - new Vector2(4f, 6f) * ui);
        if (ImGui.InvisibleButton("##prev-card", new Vector2(22f, 28f) * ui))
            StepCard(-1);
        ImGui.SetCursorScreenPos(right - new Vector2(4f, 6f) * ui);
        if (ImGui.InvisibleButton("##next-card", new Vector2(22f, 28f) * ui))
            StepCard(1);
    }

    private void StepCard(int direction)
    {
        CompanionV2.Summary[] list;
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
            if (saved.Zoom > 0f)
                CardFace.Zoom = Math.Clamp(saved.Zoom, 0.55f, 2.4f);
            identityCardId = string.IsNullOrWhiteSpace(saved.Identity) ? null : saved.Identity.Trim();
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
            File.WriteAllText(dexPath, JsonSerializer.Serialize(new DexState(favorites.ToArray(), seen.ToArray(), Zoom: CardFace.Zoom, Identity: identityCardId)));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not save PetoDex collection.");
        }
    }

    private void DrawCardAlts(Vector2 visual, Vector2 tilt)
    {
        ImGui.SetCursorScreenPos(CardFace.OnCard(visual, CardFace.DrawWidth, tilt, 22f, 84f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0f, 0f, 0f, 0f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.23f, 0.18f, 0.27f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.32f, 0.25f, 0.36f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.41f, 0.31f, 0.23f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
        try
        {
            using (fonts.Ui.Push())
            {
                ImGui.BeginChild("##card-alts", new Vector2(CardFace.DrawWidth - 44f * CardFace.UiScale, CardFace.DrawHeight - 168f * CardFace.UiScale), false, ImGuiWindowFlags.NoBackground);
                try
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.91f, 0.78f, 0.53f, 1f));
                    try
                    {
                        ImGui.TextUnformatted("Alternate characters");
                    }
                    finally
                    {
                        ImGui.PopStyleColor();
                    }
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
                            ImGui.Image(alt.Texture.Handle, new Vector2(42f, 42f) * CardFace.UiScale);
                            ImGui.SameLine();
                        }

                        ImGui.BeginGroup();
                        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.96f, 0.94f, 0.90f, 1f));
                        try
                        {
                            ImGui.TextUnformatted(alt.Name);
                        }
                        finally
                        {
                            ImGui.PopStyleColor();
                        }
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
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(4);
        }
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

    private void Disconnect()
    {
        var current = token;
        token = null;
        TokenStore.Clear();
        if (!string.IsNullOrEmpty(current))
            _ = RevokeAsync(current);
        selectedId = null;
        openCardId = null;
        connectionsOpen = false;
        lock (gate)
        {
            cards.Clear();
            openCard = null;
            portraitPixels = null;
        }

        ReleasePortrait();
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
        duelOpen = false;
        duelUi.Close();
        cardOpen = false;
        opening = false;
        altsOpen = false;
        viewingAlt = -1;
        status = "Not paired.";
    }

    private async Task RevokeAsync(string current)
    {
        try
        {
            await api.DisconnectAsync(current, lifetime.Token);
        }
        catch (Exception)
        {
            Log.Warning("PetoDex could not revoke the pairing.");
        }
    }

    private void NoteSyncBackoff(Exception ex)
    {
        if (ex is HttpRequestException http && http.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound or HttpStatusCode.TooManyRequests)
            return;

        syncFailures++;
        var delay = GalleryBackoffSeconds[Math.Min(syncFailures, GalleryBackoffSeconds.Length) - 1];
        var jitter = Random.Shared.Next(0, 1000);
        retryAfter = DateTimeOffset.UtcNow.AddSeconds(delay).AddMilliseconds(jitter);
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
        if (ex is InvalidOperationException refresh && refresh.Message == "Refresh the directory.")
            return "PetoDex changed. Refresh the list.";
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

    private static List<CompanionV2.Summary> Sanitize(List<CompanionV2.Summary>? source)
    {
        var clean = new List<CompanionV2.Summary>();
        if (source == null)
            return clean;

        foreach (var card in source)
        {
            if (card == null || string.IsNullOrWhiteSpace(card.Id))
                continue;

            var name = string.IsNullOrWhiteSpace(card.DisplayName) ? card.Id : card.DisplayName;
            clean.Add(new CompanionV2.Summary(card.Id, name));
        }

        return clean;
    }

    private string NameOf(string id)
    {
        lock (gate)
            return cards.FirstOrDefault(card => card.Id == id)?.DisplayName ?? id;
    }

    private string IdentityLabel()
    {
        if (string.IsNullOrWhiteSpace(identityCardId))
            return "Your card is not registered.";

        lock (gate)
        {
            var card = cards.FirstOrDefault(entry => entry.Id == identityCardId);
            if (card == null)
                return "Registered card is not in this list.";
            var name = string.IsNullOrWhiteSpace(card.DisplayName) ? "Registered" : card.DisplayName;
            return "Your card: " + name;
        }
    }

    private async Task FindMyCardAsync()
    {
        if (token == null || !cacheVerified)
        {
            status = "Cards are still loading.";
            return;
        }

        if (!TryLocalName(out var character))
        {
            status = "Log in to a character first.";
            return;
        }

        var current = token;
        busy = true;
        status = "Looking for your card…";
        try
        {
            await LoadMissingProfilesAsync(current);
            await OnFramework(() => FinishIdentityScan(current, character));
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                status = Friendly(ex);
                Log.Warning("PetoDex could not scan for your card.");
            });
        }
        finally
        {
            await OnFramework(() => busy = false);
        }
    }

    private void FinishIdentityScan(string current, string character)
    {
        if (token != current)
            return;

        var matches = new List<string>();
        var missing = false;
        lock (gate)
        {
            foreach (var card in cards)
            {
                if (!gallery.TryGetValue(card.Id, out var face) || face.Card.ValueKind != JsonValueKind.Object)
                {
                    missing = true;
                    continue;
                }

                if (ClaimsCharacter(face.Card, character))
                    matches.Add(card.Id);
            }
        }

        if (missing)
        {
            status = "Some cards could not be read. Try again.";
            return;
        }

        if (matches.Count == 0)
        {
            status = "No card matches this character.";
            return;
        }

        if (matches.Count > 1)
        {
            status = "More than one card matches this character.";
            return;
        }

        identityCardId = matches[0];
        SaveDex();
        BindLocalIdentity();
        status = IdentityLabel();
    }

    private void BindLocalIdentity()
    {
        if (string.IsNullOrWhiteSpace(identityCardId))
            return;

        var player = Objects.LocalPlayer;
        if (player == null)
            return;

        var name = player.Name.ToString()?.Trim() ?? "";
        var world = player.HomeWorld.ValueNullable?.Name.ToString() ?? "";
        if (name.Length == 0 || world.Length == 0)
            return;

        var key = Key(name, world);
        var existing = maps.FirstOrDefault(entry => entry.Key == key);
        if (existing != null && existing.CardId == identityCardId)
            return;

        maps.RemoveAll(entry => entry.Key == key);
        maps.Add(new MapEntry(name, world, identityCardId));
        SaveMaps();
    }

    private void TickPairing()
    {
        if (pairSession == null || pairBusy || DateTimeOffset.UtcNow < nextPairPoll)
            return;
        if (!windowOpen && !cardOpen && !duelOpen)
            return;

        nextPairPoll = DateTimeOffset.UtcNow.AddSeconds(5);
        _ = PollPairAsync();
    }

    private async Task CreatePairAsync()
    {
        if (string.IsNullOrWhiteSpace(identityCardId))
        {
            pairStatus = "Find your card first.";
            return;
        }

        pairBusy = true;
        pairStatus = "Creating a pair code…";
        try
        {
            if (pairSession != null)
                await pairing.LeaveAsync(pairSession, lifetime.Token);

            var created = await pairing.CreateAsync(lifetime.Token);
            await OnFramework(() =>
            {
                pairSession = created.Token;
                pairCode = created.Code;
                PairStore.Save(created.Token);
                announcedKey = "";
                pairStatus = "Give this code to the other player.";
            });
            await AnnouncePairAsync();
        }
        catch (Exception)
        {
            await OnFramework(() => pairStatus = "Could not reach the pairing server.");
            Log.Warning("PetoDex could not create a pair code.");
        }
        finally
        {
            pairBusy = false;
        }
    }

    private async Task JoinPairAsync(string code)
    {
        if (string.IsNullOrWhiteSpace(identityCardId))
        {
            pairStatus = "Find your card first.";
            return;
        }

        pairBusy = true;
        pairStatus = "Joining…";
        try
        {
            var session = await pairing.JoinAsync(code, lifetime.Token);
            await OnFramework(() =>
            {
                pairSession = session;
                pairCode = "";
                PairStore.Save(session);
                announcedKey = "";
                pairStatus = "Paired. Waiting for the other character.";
            });
            await AnnouncePairAsync();
            await PollPairAsync();
        }
        catch (Exception ex)
        {
            await OnFramework(() => pairStatus = ex is InvalidOperationException ? ex.Message : "Could not reach the pairing server.");
            Log.Warning("PetoDex could not join a pair.");
        }
        finally
        {
            pairBusy = false;
        }
    }

    private async Task LeavePairAsync()
    {
        var session = pairSession;
        pairBusy = true;
        try
        {
            if (session != null)
                await pairing.LeaveAsync(session, lifetime.Token);
        }
        catch (Exception)
        {
            Log.Warning("PetoDex could not leave the pair cleanly.");
        }
        finally
        {
            await OnFramework(() =>
            {
                PairStore.Clear();
                pairSession = null;
                pairCode = "";
                announcedKey = "";
                pairStatus = "Not paired with another plugin.";
                pairPartner = "";
                duelWire.Clear();
                pairBusy = false;
            });
        }
    }

    private async Task PollPairAsync()
    {
        var session = pairSession;
        if (session == null)
            return;

        try
        {
            await AnnouncePairAsync();
            var state = await pairing.StatusAsync(session, lifetime.Token);
            await OnFramework(() => ApplyPairStatus(state));
        }
        catch (Exception ex)
        {
            await OnFramework(() =>
            {
                if (ex is InvalidOperationException && ex.Message == "Pair again.")
                {
                    PairStore.Clear();
                    pairSession = null;
                    pairCode = "";
                    pairStatus = "Pairing expired. Create a new code.";
                    return;
                }

                pairStatus = "Pairing server is unavailable.";
            });
        }
    }

    private async Task AnnouncePairAsync()
    {
        var session = pairSession;
        if (session == null || string.IsNullOrWhiteSpace(identityCardId))
            return;

        string name = "";
        string world = "";
        await OnFramework(() =>
        {
            var player = Objects.LocalPlayer;
            name = player?.Name.ToString()?.Trim() ?? "";
            world = player?.HomeWorld.ValueNullable?.Name.ToString() ?? "";
        });
        if (name.Length == 0 || world.Length == 0)
            return;

        var key = identityCardId + "@" + name + "@" + world;
        if (key == announcedKey)
            return;

        await pairing.AnnounceAsync(session, identityCardId, NameOf(identityCardId), name, world, lifetime.Token);
        announcedKey = key;
    }

    private void ApplyPairStatus(PairingClient.Status state)
    {
        if (!state.Paired)
        {
            pairCode = state.Code ?? pairCode;
            pairStatus = pairCode.Length > 0 ? "Give this code to the other player." : "Waiting for the other player.";
            return;
        }

        pairCode = "";
        if (state.Partner == null || state.Partner.Name.Length == 0 || state.Partner.World.Length == 0 || state.Partner.CardId.Length == 0)
        {
            pairStatus = "Paired. Waiting for the other character.";
            return;
        }

        var key = Key(state.Partner.Name, state.Partner.World);
        var existing = maps.FirstOrDefault(entry => entry.Key == key);
        if (existing == null || existing.CardId != state.Partner.CardId)
        {
            maps.RemoveAll(entry => entry.Key == key);
            maps.Add(new MapEntry(state.Partner.Name, state.Partner.World, state.Partner.CardId));
            SaveMaps();
        }

        pairPartner = state.Partner.CardName;
        duelWire.Partner = pairPartner;
        pairStatus = "Paired with " + state.Partner.CardName + ".";
    }

    private void TickDuel()
    {
        if (pairSession == null || duelPolling || duelWire.Busy || DateTimeOffset.UtcNow < nextDuelPoll)
            return;
        if (!duelOpen && !windowOpen)
            return;

        nextDuelPoll = DateTimeOffset.UtcNow.AddSeconds(1);
        _ = PollDuelAsync();
    }

    private async Task PollDuelAsync()
    {
        var session = pairSession;
        if (session == null)
            return;

        duelPolling = true;
        try
        {
            var table = await pairing.DuelStateAsync(session, lifetime.Token);
            await OnFramework(() => ApplyDuelTable(table));
        }
        catch (Exception ex)
        {
            Log.Warning("PetoDex could not read the duel. {Kind}.", ex.GetType().Name);
            await OnFramework(() => duelWire.Notice = "Could not reach the duel.");
        }
        finally
        {
            duelPolling = false;
        }
    }

    private void ApplyDuelTable(PairingClient.DuelTable table)
    {
        if (!table.Paired)
        {
            duelWire.Clear();
            return;
        }

        duelWire.Partner = pairPartner;
        if (duelWire.Notice == "Could not reach the duel.")
            duelWire.Notice = "";
        if (table.Status == "active")
            duelWire.Start(table);
        else
            duelWire.ReadLobby(table);

        if (table.Incoming)
            pairStatus = (pairPartner.Length > 0 ? pairPartner : "Your partner") + " challenged you to a duel.";
    }

    private void ChallengeDuel()
    {
        if (!duelWire.Busy)
            _ = ChallengeDuelAsync();
    }

    private async Task ChallengeDuelAsync()
    {
        var session = pairSession;
        var deck = LocalDuelDeck();
        if (session == null)
        {
            duelWire.Notice = "Pair with another player first.";
            return;
        }

        duelWire.Busy = true;
        try
        {
            await pairing.DuelOfferAsync(session, deck, lifetime.Token);
            var table = await pairing.DuelStateAsync(session, lifetime.Token);
            await OnFramework(() => ApplyDuelTable(table));
        }
        catch (Exception ex)
        {
            await OnFramework(() => duelWire.Notice = ex is InvalidOperationException ? ex.Message : "Could not challenge.");
        }
        finally
        {
            duelWire.Busy = false;
        }
    }

    private void AcceptDuel()
    {
        if (!duelWire.Busy)
            _ = AcceptDuelAsync();
    }

    private async Task AcceptDuelAsync()
    {
        var session = pairSession;
        var deck = LocalDuelDeck();
        if (session == null)
        {
            duelWire.Notice = "Pair with another player first.";
            return;
        }

        duelWire.Busy = true;
        try
        {
            await pairing.DuelAcceptAsync(session, deck, lifetime.Token);
            var table = await pairing.DuelStateAsync(session, lifetime.Token);
            await OnFramework(() => ApplyDuelTable(table));
        }
        catch (Exception ex)
        {
            await OnFramework(() => duelWire.Notice = ex is InvalidOperationException ? ex.Message : "Could not accept the duel.");
        }
        finally
        {
            duelWire.Busy = false;
        }
    }

    private void LeaveDuel()
    {
        _ = LeaveDuelAsync();
    }

    private async Task LeaveDuelAsync()
    {
        var session = pairSession;
        try
        {
            if (session != null)
                await pairing.DuelEndAsync(session, lifetime.Token);
        }
        catch (Exception)
        {
            Log.Warning("PetoDex could not close the duel cleanly.");
        }
        finally
        {
            await OnFramework(() => duelWire.Clear());
        }
    }

    private bool SendDuelMove(DuelMove move)
    {
        if (duelWire.Busy)
            return false;
        _ = SendDuelMoveAsync(move);
        return true;
    }

    private async Task SendDuelMoveAsync(DuelMove move)
    {
        var session = pairSession;
        if (session == null)
            return;

        duelWire.Busy = true;
        try
        {
            await pairing.DuelActAsync(session, move, lifetime.Token);
            var table = await pairing.DuelStateAsync(session, lifetime.Token);
            await OnFramework(() => ApplyDuelTable(table));
        }
        catch (Exception ex)
        {
            await OnFramework(() => duelWire.Notice = ex is InvalidOperationException ? ex.Message : "Could not send that move.");
        }
        finally
        {
            duelWire.Busy = false;
        }
    }

    private string LocalDuelDeck()
    {
        string? key = null;
        string display = "";
        lock (gate)
        {
            if (!string.IsNullOrWhiteSpace(identityCardId)
                && gallery.TryGetValue(identityCardId, out var face)
                && face.Card.ValueKind == JsonValueKind.Object)
                key = DeckBook.KeyFor(face.Card);
            else if (!string.IsNullOrWhiteSpace(identityCardId))
                display = cards.FirstOrDefault(card => card.Id == identityCardId)?.DisplayName ?? "";
        }

        if (key == null && display.Length > 0)
        {
            using var doc = JsonDocument.Parse("{\"displayName\":" + JsonSerializer.Serialize(display) + "}");
            key = DeckBook.KeyFor(doc.RootElement);
        }

        return DuelDeck.KeyOrShia(key);
    }

    private static bool ClaimsCharacter(JsonElement card, string character)
    {
        if (ExactField(card, "realName", character) || ExactField(card, "name", character) || ExactField(card, "displayName", character))
            return true;

        if (!card.TryGetProperty("alts", out var alts) || alts.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var alt in alts.EnumerateArray())
        {
            if (alt.ValueKind == JsonValueKind.Object && ExactField(alt, "name", character))
                return true;
        }

        return false;
    }

    private static bool ExactField(JsonElement card, string field, string character)
    {
        if (!card.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
            return false;
        var text = value.GetString()?.Trim() ?? "";
        return text.Length > 0 && string.Equals(text, character, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryLocalName(out string name)
    {
        name = Objects.LocalPlayer?.Name.ToString()?.Trim() ?? "";
        return name.Length > 0;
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

    private sealed record DexState(string[] Favorites, string[] Seen, string[]? Collected = null, float Zoom = 1f, string? Identity = null);

    internal sealed class GalleryFace
    {
        public string Id { get; init; } = "";
        public JsonElement Card { get; set; }
        public string ProfileStamp { get; set; } = "";
        public string PortraitStamp { get; set; } = "";
        public string ThumbStamp { get; set; } = "";
        public bool ThumbReady { get; set; }
        public bool PortraitReady { get; set; }
        public byte[]? Pixels { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public byte[]? PortraitPixels { get; set; }
        public int PortraitWidth { get; set; }
        public int PortraitHeight { get; set; }
        public IDalamudTextureWrap? Texture { get; set; }
        public IDalamudTextureWrap? PortraitTexture { get; set; }
    }

    private sealed class AltFace
    {
        public string Name { get; init; } = "";
        public byte[]? Pixels { get; set; }
        public int Width { get; init; }
        public int Height { get; init; }
        public IDalamudTextureWrap? Texture { get; set; }
    }

    private sealed record MapEntry(string Name, string World, string CardId)
    {
        public string Key => Plugin.Key(Name, World);
    }
}
