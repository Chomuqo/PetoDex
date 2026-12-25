using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;

namespace PetoDex;

internal sealed class DuelUi
{
    private static readonly Vector4 Gold = Rgb(0xF2, 0xC8, 0x88);
    private static readonly Vector4 GoldDeep = Rgb(0xC9, 0xA1, 0x5A);
    private static readonly Vector4 Ink = Rgb(0xF4, 0xEF, 0xE6);
    private static readonly Vector4 InkSoft = Rgb(0xD8, 0xD0, 0xC6);
    private static readonly Vector4 Mute = Rgb(0xBE, 0xAA, 0xBA);
    private static readonly Vector4 Chassis = Rgb(0x12, 0x0E, 0x17);
    private static readonly Vector4 Plum = Rgb(0x30, 0x24, 0x38);
    private static readonly Vector4 PlumDeep = Rgb(0x1B, 0x16, 0x22);
    private static readonly Vector4 Screen = Rgb(0x16, 0x11, 0x1C);
    private static readonly Vector4 Cream = Rgb(0xED, 0xCE, 0xA2);
    private static readonly Vector4 CreamInk = Rgb(0x26, 0x19, 0x26);
    private static readonly Vector4 Border = Rgb(0x8D, 0x73, 0x54);
    private static readonly Vector4 Felt = Rgb(0x1A, 0x24, 0x22);
    private static readonly Vector4 FeltDeep = Rgb(0x12, 0x1A, 0x18);
    private static readonly Vector4 Wood = Rgb(0x4A, 0x30, 0x1E);
    private static readonly Vector4 WoodDeep = Rgb(0x2C, 0x1C, 0x12);
    private static readonly Vector4 LifeRed = Rgb(0xD4, 0x6A, 0x72);

    private DuelMatch? match;
    private bool networked;
    private DuelWire? wire;
    private Action? onStartOnline;
    private Action<string>? onJoinOnline;
    private Action? onDecline;
    private Func<DuelMove, bool>? onMove;
    private string lobbyJoin = "";
    private string youKey = "shia";
    private string foeKey = "cecilia";
    private int localSeat;
    private int handPick = -1;
    private int fieldPick = -1;
    private int blockPick = -1;
    private int dragHand = -1;
    private bool dragMoved;
    private int lastFieldUid = -1;
    private double lastFieldTime;
    private readonly Dictionary<int, Vector2> pieceAt = [];
    private Vector2 dropMin;
    private Vector2 dropMax;
    private bool dropReady;
    private float aiWait;
    private string notice = "";
    private bool placed;
    private bool arenaPlaced;
    private float fieldScale = 0.22f;
    private float handScale = 0.26f;
    private float fieldRow = 120f;
    private float handRow = 140f;
    private float uiScale = 1f;
    private float leftWidth = 168f;
    private float rightWidth = 220f;
    private DuelCard? hoverCard;
    private DuelPiece? hoverPiece;
    private bool hoverBack;
    public void Draw(ref bool open, CardFonts fonts, IDalamudTextureWrap? seal, DuelWire? net, Action startOnline, Action<string> joinOnline, Action decline, Func<DuelMove, bool> move)
    {
        wire = net;
        onStartOnline = startOnline;
        onJoinOnline = joinOnline;
        onDecline = decline;
        onMove = move;
        localSeat = net?.Live == true ? net.LocalSeat : 0;
        if (net?.Live == true)
        {
            match = net.Match;
            networked = true;
        }
        else if (networked)
        {
            match = null;
            networked = false;
        }

        var view = ImGui.GetMainViewport().Size;
        var screen = CardFace.ScreenScale;
        var wide = Math.Clamp(1180f * screen, 760f, Math.Max(760f, view.X - 48f));
        var tall = Math.Clamp(860f * screen, 620f, Math.Max(620f, view.Y - 48f));
        var lobby = new Vector2(Math.Min(560f * screen, view.X - 48f), Math.Min(620f * screen, view.Y - 48f));
        ImGui.SetNextWindowSizeConstraints(
            new Vector2(Math.Min(480f * screen, view.X - 24f), Math.Min(420f * screen, view.Y - 24f)),
            new Vector2(Math.Max(wide, view.X - 16f), Math.Max(tall, view.Y - 16f)));
        if (!placed)
        {
            ImGui.SetNextWindowSize(match == null ? lobby : new Vector2(wide, tall), ImGuiCond.Always);
            placed = true;
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var visible = ImGui.Begin(
            "PetoDex duel",
            ref open,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoCollapse);
        ImGui.PopStyleVar(2);
        if (!visible)
        {
            ImGui.End();
            if (!open)
                Close();
            return;
        }

        if (!open)
            Close();

        try
        {
            var origin = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();
            if (match != null && !arenaPlaced)
            {
                ImGui.SetWindowSize(new Vector2(wide, tall));
                arenaPlaced = true;
            }
            else if (match == null && arenaPlaced)
            {
                ImGui.SetWindowSize(lobby);
                arenaPlaced = false;
            }

            DrawChassis(origin, size, fonts, seal);
            using (fonts.Ui.Push())
            {
                ImGui.SetWindowFontScale(CardFace.ScreenFontBoost);
                ImGui.SetCursorPos(new Vector2(22f, 78f) * screen);
                ImGui.BeginChild("##duel-body", new Vector2(size.X - 44f * screen, size.Y - 100f * screen), false, ImGuiWindowFlags.NoBackground);
                try
                {
                    uiScale = screen;
                    MeasureScale();
                    if (match == null)
                        DrawLobby();
                    else
                        DrawMatch(fonts, seal);
                }
                finally
                {
                    ImGui.EndChild();
                }

                Drag(origin, size);
                DrawClose(origin, size, fonts, ref open);
                ImGui.SetWindowFontScale(1f);
            }
            if (!open)
                Close();
        }
        finally
        {
            ImGui.End();
        }
    }

    private void MeasureScale()
    {
        var avail = ImGui.GetContentRegionAvail();
        leftWidth = 210f * uiScale;
        rightWidth = Math.Clamp(avail.X * 0.22f, 190f * uiScale, 340f * uiScale);
        var center = Math.Max(220f, avail.X - leftWidth - rightWidth - 16f * uiScale);

        var handCount = Math.Max(1, match?.Sides[localSeat].Hand.Count ?? 5);
        var line = ImGui.GetTextLineHeightWithSpacing();
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var stat = 14f * uiScale + spacing;
        var chrome = match == null
            ? 140f * uiScale
            : line * 8f + 64f * uiScale + stat * 4f + spacing * 8f + 24f * uiScale;
        var body = Math.Max(180f, avail.Y - chrome);
        FitBoard(body, center, handCount);
    }

    private void FitBoard(float body, float center, int handCount)
    {
        var handByWidth = (center - 20f * uiScale) / (Math.Max(1, handCount) * DeckCard.Width);
        var handByHeight = body * 0.32f / DeckCard.Height;
        handScale = Math.Clamp(MathF.Min(handByHeight, handByWidth), 0.12f, 2.4f * uiScale);
        handRow = DeckCard.Height * handScale;

        fieldRow = Math.Max(48f, (body - handRow) / 4f);
        fieldScale = Math.Clamp(fieldRow / DeckCard.Height, 0.10f, 2.4f * uiScale);
        fieldRow = DeckCard.Height * fieldScale;

        var leftover = body - handRow - fieldRow * 4f;
        if (leftover > 4f)
        {
            fieldScale = Math.Clamp((fieldRow + leftover / 4f) / DeckCard.Height, fieldScale, 2.4f * uiScale);
            fieldRow = DeckCard.Height * fieldScale;
            leftover = body - handRow - fieldRow * 4f;
        }

        if (leftover > 4f)
        {
            var grown = Math.Min(handByWidth, (handRow + leftover) / DeckCard.Height);
            handScale = Math.Clamp(grown, handScale, 2.4f * uiScale);
            handRow = DeckCard.Height * handScale;
        }
    }

    private void MeasureBoard(DuelMatch game)
    {
        var avail = ImGui.GetContentRegionAvail();
        var line = ImGui.GetTextLineHeightWithSpacing();
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var extra = 0;
        if (game.Stack.Count > 0)
            extra++;
        if (game.DrawGame || game.Winner != null)
            extra++;
        if (notice.Length > 0 || (networked && wire != null && wire.Notice.Length > 0))
            extra++;
        if (CombatHint(game).Length > 0)
            extra++;
        if (game.LastError.Length > 0)
            extra++;

        var cast = game.Waiting != null ? Math.Max(54f, fieldRow * 0.42f) : 0f;
        var chrome = 38f * uiScale * 2f + 22f * uiScale * 2f + 18f * uiScale * 4f + 30f * uiScale + 116f * uiScale + cast + line * extra + spacing * 8f + 18f * uiScale;
        var body = Math.Max(160f, avail.Y - chrome);
        FitBoard(body, avail.X, game.Sides[localSeat].Hand.Count);
    }

    public void Close()
    {
        if (networked || wire?.InLobby == true || wire?.Live == true)
            onDecline?.Invoke();
        match = null;
        networked = false;
        handPick = -1;
        fieldPick = -1;
        blockPick = -1;
        dragHand = -1;
        dragMoved = false;
        notice = "";
        hoverCard = null;
        hoverPiece = null;
        hoverBack = false;
    }

    private void StartPractice()
    {
        match = DuelMatch.Start(DuelDeck.Practice(youKey), DuelDeck.Practice(foeKey), Environment.TickCount);
        networked = false;
        localSeat = 0;
        handPick = -1;
        fieldPick = -1;
        blockPick = -1;
        dragHand = -1;
        dragMoved = false;
        notice = "";
        aiWait = 0.4f;
        arenaPlaced = false;
    }

    private float LobbyScale()
    {
        var avail = ImGui.GetContentRegionAvail();
        var byWidth = avail.X / 560f;
        var byHeight = avail.Y / 640f;
        return Math.Clamp(MathF.Min(MathF.Max(uiScale, MathF.Min(byWidth, byHeight)), 2.4f * uiScale), uiScale, 2.6f);
    }

    private void DrawLobby()
    {
        var scale = LobbyScale();
        ImGui.SetWindowFontScale(CardFace.ScreenFontBoost * (scale / Math.Max(uiScale, 0.01f)));
        var width = Math.Min(520f * scale, ImGui.GetContentRegionAvail().X - 16f * scale);
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - width) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);
        ImGui.BeginChild("##duel-lobby", new Vector2(width, 0f), false, ImGuiWindowFlags.NoBackground);
        try
        {
            Caption("ONLINE");
            if (wire != null && wire.Notice.Length > 0)
                ImGui.TextColored(Mute, wire.Notice);
            else
                ImGui.TextColored(Mute, "Start a lobby, or join one with a code.");
            ImGui.Dummy(new Vector2(0f, 8f * scale));

            if (wire?.InLobby == true)
            {
                ImGui.TextColored(InkSoft, "Seat 1");
                ImGui.TextColored(Gold, wire.LocalSeat == 0 ? "You" : (wire.Partner.Length > 0 ? wire.Partner : "Host"));
                ImGui.Dummy(new Vector2(0f, 4f * scale));
                ImGui.TextColored(InkSoft, "Seat 2");
                ImGui.TextColored(Gold, wire.Seated ? (wire.LocalSeat == 1 ? "You" : (wire.Partner.Length > 0 ? wire.Partner : "Joined")) : "Waiting");
                if (wire.Code.Length > 0)
                {
                    ImGui.Dummy(new Vector2(0f, 8f * scale));
                    ImGui.TextColored(Gold, "Code: " + wire.Code);
                }
                ImGui.Dummy(new Vector2(0f, 8f * scale));
                if (ThemedButton("Leave lobby", new Vector2(-1f, 36f * scale), primary: false))
                    onDecline?.Invoke();
            }
            else
            {
                if (ThemedButton("Start online duel", new Vector2(-1f, 38f * scale), primary: true))
                    onStartOnline?.Invoke();
                ImGui.Dummy(new Vector2(0f, 6f * scale));
                ImGui.SetNextItemWidth(-1f);
                ImGui.InputTextWithHint("##lobby-join", "Enter lobby code", ref lobbyJoin, 8);
                if (ThemedButton("Join lobby", new Vector2(-1f, 36f * scale), primary: false))
                    onJoinOnline?.Invoke(lobbyJoin);
            }

            ImGui.Dummy(new Vector2(0f, 16f * scale));
            Caption("PRACTICE");
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            ImGui.TextColored(Mute, "Third Edition rules. Devotion, Independence, Impulse, Kinship, Authority.");
            ImGui.PopTextWrapPos();
            ImGui.Dummy(new Vector2(0f, 8f * scale));
            ImGui.TextColored(InkSoft, "Your deck");
            DeckPick("you", ref youKey, scale);
            ImGui.Dummy(new Vector2(0f, 8f * scale));
            ImGui.TextColored(InkSoft, "Opponent deck");
            DeckPick("foe", ref foeKey, scale);
            ImGui.Dummy(new Vector2(0f, 12f * scale));
            if (ThemedButton("Start duel", new Vector2(-1f, 38f * scale), primary: true))
                StartPractice();
        }
        finally
        {
            ImGui.EndChild();
            ImGui.SetWindowFontScale(CardFace.ScreenFontBoost);
        }
    }

    private void DeckPick(string id, ref string key, float scale)
    {
        var gap = 8f * scale;
        var height = 34f * scale;
        var third = Math.Max(64f, (ImGui.GetContentRegionAvail().X - gap * 2f) / 3f);
        if (Pick("Shia##" + id, new Vector2(third, height), key == "shia"))
            key = "shia";
        ImGui.SameLine(0f, gap);
        if (Pick("Cecilia##" + id, new Vector2(third, height), key == "cecilia"))
            key = "cecilia";
        ImGui.SameLine(0f, gap);
        if (Pick("Kiku##" + id, new Vector2(third, height), key == "kiku"))
            key = "kiku";
        if (Pick("Kina##" + id, new Vector2(third, height), key == "kina"))
            key = "kina";
        ImGui.SameLine(0f, gap);
        if (Pick("Vix##" + id, new Vector2(third, height), key == "vix"))
            key = "vix";
        ImGui.SameLine(0f, gap);
        if (Pick("Mock##" + id, new Vector2(third, height), key == "mock"))
            key = "mock";
    }

    private void DrawMatch(CardFonts fonts, IDalamudTextureWrap? seal)
    {
        var game = match!;
        if (!networked)
            TickAi(game);
        hoverCard = null;
        hoverPiece = null;
        hoverBack = false;
        dropReady = false;
        pieceAt.Clear();

        TickResolve(game);
        DrawTable(seal);
        var inset = 18f * uiScale;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + inset);
        var height = ImGui.GetContentRegionAvail().Y;
        ImGui.BeginChild("##duel-left", new Vector2(leftWidth, height), false, ImGuiWindowFlags.NoBackground);
        try
        {
            DrawLog(game);
        }
        finally
        {
            ImGui.EndChild();
        }

        ImGui.SameLine(0f, 8f * uiScale);
        var center = Math.Max(220f, ImGui.GetContentRegionAvail().X - rightWidth - inset - 8f * uiScale);
        ImGui.BeginChild("##duel-center", new Vector2(center, height), false, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar);
        try
        {
            MeasureBoard(game);
            var foe = 1 - localSeat;
            DrawSeatBar(game, foe, fonts, seal);
            DrawEssenceBar(game, foe);
            DrawField(game, foe, fonts, seal, lands: true);
            DrawField(game, foe, fonts, seal, lands: false);

            DrawPhaseStrip(game);
            var combatHint = CombatHint(game);
            if (combatHint.Length > 0)
                ImGui.TextColored(Gold, combatHint);
            DrawCasting(game, fonts);
            if (game.Stack.Count > 0)
                ImGui.TextColored(InkSoft, string.Join("  ·  ", game.Stack.Select(item => item.Card.Title)));
            if (game.DrawGame)
                ImGui.TextColored(Gold, "Draw.");
            else if (game.Winner != null)
                ImGui.TextColored(Gold, game.Sides[game.Winner.Value].Name + " wins.");
            if (notice.Length > 0)
                ImGui.TextColored(Mute, notice);
            else if (networked && wire != null && wire.Notice.Length > 0)
                ImGui.TextColored(Mute, wire.Notice);
            if (game.LastError.Length > 0)
                ImGui.TextColored(Rgb(0xE0, 0x8A, 0x8A), game.LastError);

            DrawActions(game);

            DrawField(game, localSeat, fonts, seal, lands: false);
            DrawBlockArrows(game);
            DrawField(game, localSeat, fonts, seal, lands: true);
            DrawSeatBar(game, localSeat, fonts, seal);
            DrawEssenceBar(game, localSeat);
            DrawHand(game, fonts, seal);
        }
        finally
        {
            ImGui.EndChild();
        }

        ImGui.SameLine(0f, 8f * uiScale);
        ImGui.BeginChild("##duel-right", new Vector2(rightWidth, height), false, ImGuiWindowFlags.NoBackground);
        try
        {
            DrawPreview(game, fonts, seal);
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private void TickAi(DuelMatch game)
    {
        var aiTurn = game.Winner == null && !game.DrawGame && (game.Prompt?.Seat == 1 || (game.Prompt == null && (game.Priority == 1 || (game.Declaring && ((game.Phase == DuelPhase.Attackers && game.Turn == 1) || (game.Phase == DuelPhase.Blockers && game.Turn == 0))))));
        if (!aiTurn)
            return;

        aiWait -= ImGui.GetIO().DeltaTime;
        if (aiWait > 0f)
            return;

        DuelAi.Act(game);
        aiWait = 0.45f;
        notice = "";
    }

    private void TickResolve(DuelMatch game)
    {
        if (networked || game.Waiting == null || game.Priority != localSeat || game.Prompt != null || game.Winner != null || game.DrawGame)
            return;
        if (CanRespond(game))
            return;

        aiWait -= ImGui.GetIO().DeltaTime;
        if (aiWait > 0f)
            return;

        game.Pass(localSeat);
        aiWait = 0.35f;
    }

    private bool CanRespond(DuelMatch game)
    {
        for (var i = 0; i < game.Sides[localSeat].Hand.Count; i++)
        {
            if (game.Sides[localSeat].Hand[i].Fast && game.CanCastNow(localSeat, i))
                return true;
        }

        return false;
    }

    private void DrawField(DuelMatch game, int seat, CardFonts fonts, IDalamudTextureWrap? seal, bool lands)
    {
        var field = game.Sides[seat].Field.Where(piece => (piece.Card.Kind == DuelKind.Land) == lands).ToList();
        var scale = fieldScale;
        var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        var gap = Math.Max(6f, 8f * uiScale);
        DrawRowMark(lands);
        DrawZonePlate();
        var rowTop = ImGui.GetCursorPosY();
        if (seat == localSeat)
            NoteDropZone();
        if (field.Count == 0)
        {
            ImGui.Dummy(new Vector2(size.X, fieldRow));
            return;
        }

        var fit = (ImGui.GetContentRegionAvail().X - gap * Math.Max(0, field.Count - 1)) / (field.Count * DeckCard.Width);
        scale = Math.Clamp(MathF.Min(fieldScale, fit), 0.10f, 2.2f * uiScale);
        size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        var row = size.X * field.Count + gap * (field.Count - 1);
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - row) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);

        for (var i = 0; i < field.Count; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, gap);
            var piece = field[i];
            ImGui.BeginGroup();
            var pos = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##field-" + piece.Uid, size))
            {
                if (!DoubleTapLand(game, piece))
                    ClickField(game, piece);
            }
            if (ImGui.IsItemHovered())
            {
                hoverPiece = piece;
                hoverCard = piece.Card;
                hoverBack = false;
            }

            var draw = ImGui.GetWindowDrawList();
            if (piece.Card.Kind == DuelKind.Creature)
                pieceAt[piece.Uid] = pos + size * 0.5f;
            DrawPiece(draw, pos, scale, piece, game, fonts);
            if (FieldPlayable(game, piece) || BlockTarget(game, piece))
                DrawLitBorder(draw, pos, size);
            if (fieldPick == piece.Uid || blockPick == piece.Uid)
                draw.AddRect(pos - new Vector2(2f, 2f), pos + size + new Vector2(2f, 2f), ImGui.ColorConvertFloat4ToU32(Gold), 4f, ImDrawFlags.None, 2f);
            if (piece.Tapped)
            {
                draw.AddRectFilled(pos, pos + size, ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.38f)), 4f);
                DrawTapMark(draw, pos, size);
            }

            if (piece.Card.Kind == DuelKind.Creature)
                DrawStatBadge(draw, pos, size, game.PowerOf(piece), game.ToughnessOf(piece), piece.Attacking, piece.Blocking >= 0, piece.Sick);
            ImGui.EndGroup();
        }

        var used = ImGui.GetCursorPosY() - rowTop;
        if (used < fieldRow)
            ImGui.Dummy(new Vector2(1f, fieldRow - used));
    }

    private string CombatHint(DuelMatch game)
    {
        if (game.Declaring && game.Phase == DuelPhase.Attackers && game.Turn == localSeat)
            return "Click your Summons to attack, then Confirm. A Summon that entered this turn can block, but it cannot attack.";
        if (game.Declaring && game.Phase == DuelPhase.Blockers && game.Turn != localSeat)
            return blockPick < 0
                ? "Click one of your Summons, then click the attacker it will block. Confirm when ready."
                : "Now click the attacking Summon it will block.";
        return "";
    }

    private bool BlockTarget(DuelMatch game, DuelPiece piece)
    {
        return blockPick >= 0 && game.Declaring && game.Phase == DuelPhase.Blockers && game.Turn != localSeat && piece.Attacking && piece.Controller != localSeat;
    }

    private bool FieldPlayable(DuelMatch game, DuelPiece piece)
    {
        if (game.Winner != null || game.DrawGame || game.Prompt != null || piece.Controller != localSeat)
            return false;
        if (game.Declaring && game.Phase == DuelPhase.Attackers && game.Turn == localSeat)
            return piece.Card.Kind == DuelKind.Creature && !piece.Tapped && !piece.Sick && !game.Sides[1 - localSeat].Field.Any(item => item.Card.Key == "mistress-time");
        if (game.Declaring && game.Phase == DuelPhase.Blockers && game.Turn != localSeat)
            return piece.Card.Kind == DuelKind.Creature && !piece.Tapped;
        if (game.Priority != localSeat)
            return false;
        if (piece.Card.Kind == DuelKind.Land && !piece.Tapped)
            return true;
        return piece.Card.Key == "the-heart" && !piece.HeartUsed && game.CanAct(localSeat) && game.Turn == localSeat && game.Phase == DuelPhase.Main && game.Stack.Count == 0;
    }

    private static void DrawLitBorder(ImDrawListPtr draw, Vector2 pos, Vector2 size)
    {
        var pulse = 0.55f + 0.45f * MathF.Sin((float)ImGui.GetTime() * 4.2f);
        var glow = new Vector4(Gold.X, Gold.Y, Gold.Z, 0.25f + 0.35f * pulse);
        var edge = new Vector4(Cream.X, Cream.Y, Cream.Z, 0.65f + 0.35f * pulse);
        draw.AddRect(pos - new Vector2(4f, 4f), pos + size + new Vector2(4f, 4f), ImGui.ColorConvertFloat4ToU32(glow), 5f, ImDrawFlags.None, 4f);
        draw.AddRect(pos - new Vector2(1.5f, 1.5f), pos + size + new Vector2(1.5f, 1.5f), ImGui.ColorConvertFloat4ToU32(edge), 4f, ImDrawFlags.None, 2f);
    }

    private void ClickField(DuelMatch game, DuelPiece piece)
    {
        handPick = -1;
        if (game.Declaring && game.Phase == DuelPhase.Attackers && game.Turn == localSeat && piece.Controller == localSeat)
        {
            if (piece.Sick)
            {
                notice = piece.Card.Title + " entered this turn. It can block, but it cannot attack yet.";
                return;
            }

            notice = "";
            Play(game, "attack", zone: piece.Uid, apply: () => game.DeclareAttack(localSeat, piece.Uid));
            return;
        }

        if (game.Declaring && game.Phase == DuelPhase.Blockers && game.Turn != localSeat)
        {
            if (piece.Controller == localSeat)
            {
                if (piece.Card.Kind != DuelKind.Creature || piece.Tapped)
                {
                    notice = "Only an untapped Summon can block.";
                    return;
                }

                blockPick = piece.Uid;
                fieldPick = piece.Uid;
                notice = "Now click the attacker " + piece.Card.Title + " will block.";
                return;
            }

            if (blockPick < 0)
            {
                notice = "Click one of your Summons first, then click the attacker.";
                return;
            }

            if (piece.Attacking)
            {
                var blocker = blockPick;
                Play(game, "block", hand: piece.Uid, zone: blocker, apply: () => game.DeclareBlock(localSeat, blocker, piece.Uid));
                blockPick = -1;
                notice = "";
                return;
            }

            notice = "That Summon is not attacking.";
            return;
        }

        fieldPick = piece.Uid;
    }

    private bool DoubleTapLand(DuelMatch game, DuelPiece piece)
    {
        var now = ImGui.GetTime();
        var doubled = lastFieldUid == piece.Uid && now - lastFieldTime <= ImGui.GetIO().MouseDoubleClickTime;
        lastFieldUid = piece.Uid;
        lastFieldTime = now;
        if (!doubled || piece.Controller != localSeat || piece.Card.Kind != DuelKind.Land || game.Declaring)
            return false;

        if (!game.Allows(new DuelMove { Seat = localSeat, Op = "tap", Zone = piece.Uid }, out var refused))
        {
            notice = refused.Length > 0 ? refused : "That land cannot be tapped for essence.";
            return true;
        }

        notice = "";
        Play(game, "tap", zone: piece.Uid, apply: () => game.TapLand(localSeat, piece.Uid));
        return true;
    }

    private void DrawBlockArrows(DuelMatch game)
    {
        var draw = ImGui.GetWindowDrawList();
        foreach (var blocker in game.Sides.SelectMany(side => side.Field))
        {
            if (blocker.Blocking < 0 || !pieceAt.TryGetValue(blocker.Uid, out var from) || !pieceAt.TryGetValue(blocker.Blocking, out var to))
                continue;

            var delta = to - from;
            var length = delta.Length();
            if (length < 8f)
                continue;

            var dir = delta / length;
            var start = from + dir * 18f * uiScale;
            var end = to - dir * 18f * uiScale;
            var color = ImGui.ColorConvertFloat4ToU32(Gold);
            draw.AddLine(start, end, color, 2f * uiScale);
            var side = new Vector2(-dir.Y, dir.X);
            var tip = end;
            var left = end - dir * 10f * uiScale + side * 5f * uiScale;
            var right = end - dir * 10f * uiScale - side * 5f * uiScale;
            draw.AddTriangleFilled(tip, left, right, color);
        }
    }

    private void DrawHand(DuelMatch game, CardFonts fonts, IDalamudTextureWrap? seal)
    {
        var hand = game.Sides[localSeat].Hand;
        var gap = Math.Max(6f, 8f * uiScale);
        var scale = handScale;
        if (hand.Count > 0)
        {
            var fit = (ImGui.GetContentRegionAvail().X - gap * Math.Max(0, hand.Count - 1)) / (hand.Count * DeckCard.Width);
            scale = Math.Clamp(MathF.Min(handScale, fit), 0.12f, 2.4f * uiScale);
        }

        var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        var row = hand.Count == 0 ? 0f : size.X * hand.Count + gap * (hand.Count - 1);
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - row) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);
        for (var i = 0; i < hand.Count; i++)
        {
            if (i > 0)
                ImGui.SameLine(0f, gap);
            ImGui.BeginGroup();
            var pos = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##hand-" + i, size) && !dragMoved)
            {
                handPick = i;
                fieldPick = -1;
                blockPick = -1;
            }

            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 6f))
            {
                dragHand = i;
                dragMoved = true;
                handPick = i;
            }

            if (ImGui.IsItemHovered())
            {
                hoverCard = hand[i];
                hoverPiece = null;
                hoverBack = false;
            }

            var art = Art(hand[i]);
            var draw = ImGui.GetWindowDrawList();
            DeckCard.DrawFront(draw, pos, scale, hand[i].Face(), art.Texture, art.Width, art.Height, fonts);
            if (game.CanPlayLand(localSeat, i) || game.CanCastNow(localSeat, i))
                DrawLitBorder(draw, pos, size);
            if (handPick == i)
                draw.AddRect(pos - new Vector2(2f, 2f), pos + size + new Vector2(2f, 2f), ImGui.ColorConvertFloat4ToU32(Gold), 4f, ImDrawFlags.None, 2f);
            ImGui.EndGroup();
        }

        FinishHandDrag(game, fonts, scale);
    }

    private void NoteDropZone()
    {
        var min = ImGui.GetCursorScreenPos();
        var max = new Vector2(min.X + ImGui.GetContentRegionAvail().X, min.Y + fieldRow);
        if (!dropReady)
        {
            dropMin = min;
            dropMax = max;
            dropReady = true;
            return;
        }

        dropMin = new Vector2(Math.Min(dropMin.X, min.X), Math.Min(dropMin.Y, min.Y));
        dropMax = new Vector2(Math.Max(dropMax.X, max.X), Math.Max(dropMax.Y, max.Y));
    }

    private void FinishHandDrag(DuelMatch game, CardFonts fonts, float scale)
    {
        if (dragHand < 0)
            return;

        var mouse = ImGui.GetIO().MousePos;
        var overField = dropReady && mouse.X >= dropMin.X && mouse.X <= dropMax.X && mouse.Y >= dropMin.Y && mouse.Y <= dropMax.Y;
        if (dragMoved && dropReady)
        {
            var draw = ImGui.GetWindowDrawList();
            draw.AddRect(dropMin, dropMax, ImGui.ColorConvertFloat4ToU32(overField ? Gold : Border), 6f, ImDrawFlags.None, overField ? 2f : 1f);
        }

        if (dragMoved && dragHand < game.Sides[localSeat].Hand.Count)
        {
            var card = game.Sides[localSeat].Hand[dragHand];
            var art = Art(card);
            var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
            DeckCard.DrawFront(ImGui.GetForegroundDrawList(), mouse - size * 0.5f, scale, card.Face(), art.Texture, art.Width, art.Height, fonts);
        }

        if (!ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            return;

        var hand = dragHand;
        var dropped = dragMoved && overField;
        dragHand = -1;
        dragMoved = false;
        if (!dropped)
            return;

        DropHand(game, hand);
    }

    private void DropHand(DuelMatch game, int hand)
    {
        if (hand < 0 || hand >= game.Sides[localSeat].Hand.Count)
            return;

        if (!game.Allows(new DuelMove { Seat = localSeat, Op = "cast", Hand = hand }, out var refused))
        {
            notice = refused.Length > 0 ? refused : "That card cannot be played now.";
            return;
        }

        Play(game, "cast", hand, apply: () => game.Cast(localSeat, hand));
    }

    private void DrawActions(DuelMatch game)
    {
        var height = 32f * uiScale;
        var gap = 6f * uiScale;
        ImGui.Dummy(new Vector2(0f, 4f * uiScale));

        var busy = networked && wire?.Busy == true;
        var acting = !busy && game.Prompt == null && game.Winner == null && (game.CanAct(localSeat) || game.Declaring && ((game.Phase == DuelPhase.Attackers && game.Turn == localSeat) || (game.Phase == DuelPhase.Blockers && game.Turn != localSeat)));
        if (busy)
            ImGui.TextColored(Mute, "Sending…");
        else if (game.Prompt != null && game.Prompt.Seat == localSeat)
        {
            ImGui.TextColored(Gold, game.Prompt.Text);
            foreach (var choice in game.Prompt.Choices)
            {
                var id = choice.Id;
                ActionButton(choice.Label + "##" + id, height, gap, primary: false, () => Play(game, "choose", choice: id, apply: () => game.Choose(localSeat, id)));
            }

            ImGui.NewLine();
        }
        else if (!acting && game.Winner == null)
        {
            ImGui.TextColored(Mute, game.Prompt != null ? "Waiting for the other player to respond." : "Waiting for the other player.");
        }

        DuelCard? card = null;
        var hand = handPick;
        if (hand >= 0 && hand < game.Sides[localSeat].Hand.Count)
            card = game.Sides[localSeat].Hand[hand];
        var selected = game.Sides[localSeat].Field.FirstOrDefault(piece => piece.Uid == fieldPick);
        var tapLand = card == null && selected?.Card.Kind == DuelKind.Land;
        var canCast = acting && (tapLand ? Legal(game, "tap", zone: selected!.Uid) : card != null && Legal(game, "cast", hand));
        var canAttack = acting && Legal(game, "beginAttack");
        var canPass = acting && Legal(game, "pass");
        var canSacrifice = acting && card != null && card.Key is "shia-unleashed" or "kiku-ascendant" or "vix-no-holding-back" && Legal(game, "cast", hand, defense: true);
        var canHeart = acting && selected?.Card.Key == "the-heart" && Legal(game, "heart", zone: selected.Uid);
        var sacrifice = card?.Key == "kiku-ascendant" ? "Sacrifice Kiku" : card?.Key == "shia-unleashed" ? "Sacrifice Blonde and Trashy Pet" : card?.Key == "vix-no-holding-back" ? "Sacrifice Vix, Come On!" : "Sacrifice";

        SlotButton(tapLand ? "Tap" : "Cast", SlotWidth("Cast"), height, gap, primary: true, canCast, () =>
        {
            if (tapLand)
                Play(game, "tap", zone: selected!.Uid, apply: () => game.TapLand(localSeat, selected.Uid));
            else
                Play(game, "cast", hand, apply: () => game.Cast(localSeat, hand));
        });
        SlotButton("Attack", SlotWidth("Attack"), height, gap, primary: false, canAttack, () => Play(game, "beginAttack", apply: () => game.BeginAttack(localSeat)));
        SlotButton(game.Declaring ? "Confirm" : "Pass", SlotWidth("Confirm"), height, gap, primary: true, canPass, () => Play(game, "pass", apply: () => game.Pass(localSeat)));
        SlotButton("Leave duel", SlotWidth("Leave duel"), height, gap, primary: false, enabled: true, Close);
        ImGui.NewLine();
        SlotButton(sacrifice, SlotWidth("Sacrifice Blonde and Trashy Pet"), height, gap, primary: false, canSacrifice, () => Play(game, "cast", hand, defense: true, apply: () => game.Cast(localSeat, hand, alt: true)));
        SlotButton("Return Pets", SlotWidth("Return Pets"), height, gap, primary: false, canHeart, () => Play(game, "heart", zone: selected!.Uid, apply: () => game.ActivateHeart(localSeat, selected.Uid)));
        ImGui.NewLine();
        ImGui.Dummy(new Vector2(0f, 4f * uiScale));
    }

    private float SlotWidth(string label)
    {
        return Math.Max(72f * uiScale, ImGui.CalcTextSize(label).X + 22f * uiScale);
    }

    private void SlotButton(string label, float width, float height, float gap, bool primary, bool enabled, Action click)
    {
        if (ImGui.GetContentRegionAvail().X < width && ImGui.GetCursorPosX() > ImGui.GetStyle().WindowPadding.X + 1f)
            ImGui.NewLine();
        if (ThemedButton(label, new Vector2(width, height), primary, enabled))
            click();
        ImGui.SameLine(0f, gap);
    }

    private void ActionButton(string label, float height, float gap, bool primary, Action click)
    {
        var width = Math.Max(72f * uiScale, ImGui.CalcTextSize(label.Split("##")[0]).X + 22f * uiScale);
        if (ImGui.GetContentRegionAvail().X < width && ImGui.GetCursorPosX() > ImGui.GetStyle().WindowPadding.X + 1f)
            ImGui.NewLine();
        if (ThemedButton(label, new Vector2(width, height), primary))
            click();
        ImGui.SameLine(0f, gap);
    }

    private void DrawPreview(DuelMatch game, CardFonts fonts, IDalamudTextureWrap? seal)
    {
        Caption("PREVIEW");
        var card = hoverCard;
        var piece = hoverPiece;
        var back = hoverBack;

        if (card == null && handPick >= 0 && handPick < game.Sides[localSeat].Hand.Count)
            card = game.Sides[localSeat].Hand[handPick];
        else if (card == null && fieldPick >= 0)
            piece = game.Sides.SelectMany(side => side.Field).FirstOrDefault(item => item.Uid == fieldPick);

        if (piece != null)
        {
            card = piece.Card;
            back = false;
        }

        if (card == null)
        {
            return;
        }

        var avail = ImGui.GetContentRegionAvail();
        var textReserve = Math.Clamp(avail.Y * 0.32f, 110f * uiScale, avail.Y * 0.42f);
        var scale = Math.Clamp(MathF.Min((avail.X - 8f) / DeckCard.Width, (avail.Y - textReserve) / DeckCard.Height), 0.16f, 2.4f * uiScale);
        var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        var pad = Math.Max(0f, (avail.X - size.X) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);

        var pos = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var draw = ImGui.GetWindowDrawList();
        if (back)
        {
            DeckCard.DrawBack(draw, pos, scale, seal, fonts);
            ImGui.Dummy(new Vector2(0f, 8f * uiScale));
            ImGui.TextColored(Mute, "Face-down card.");
            return;
        }

        var face = card.Face();
        if (piece != null && card.Kind == DuelKind.Creature)
        {
            face = face with
            {
                Attack = game.PowerOf(piece),
                Defense = game.ToughnessOf(piece),
            };
        }

        var art = Art(card);
        DeckCard.DrawFront(draw, pos, scale, face, art.Texture, art.Width, art.Height, fonts);

        ImGui.Dummy(new Vector2(0f, 8f * uiScale));
        ImGui.TextColored(Gold, card.Title);
        var stats = card.Kind == DuelKind.Creature
            ? card.TypeLine + "   " + face.Attack + "/" + face.Defense
            : card.TypeLine;
        if (card.Kind != DuelKind.Land && card.Cost.Total > 0)
            stats += "   " + card.Cost.Words();
        ImGui.TextColored(Mute, stats);
        ImGui.Dummy(new Vector2(0f, 4f * uiScale));
        ImGui.BeginChild("##duel-preview-text", new Vector2(0f, 0f), false, ImGuiWindowFlags.NoBackground);
        try
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
            ImGui.TextColored(Ink, string.IsNullOrWhiteSpace(card.Text) ? "No effect text." : card.Text);
            ImGui.Dummy(new Vector2(0f, 8f * uiScale));
            ImGui.TextColored(Gold, PreviewCost(card));
            ImGui.PopTextWrapPos();
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private void DrawLog(DuelMatch game)
    {
        Caption("LOG");
        ImGui.Dummy(new Vector2(0f, 6f * uiScale));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Screen);
        ImGui.PushStyleColor(ImGuiCol.Border, Border);
        try
        {
            ImGui.BeginChild("##duel-log", new Vector2(0f, 0f), true);
            try
            {
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
                foreach (var line in game.Log)
                    ImGui.TextColored(Mute, line);
                ImGui.PopTextWrapPos();
                if (ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 4f)
                    ImGui.SetScrollHereY(1f);
            }
            finally
            {
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.PopStyleColor(2);
        }
    }

    private void DrawPiece(ImDrawListPtr draw, Vector2 pos, float scale, DuelPiece piece, DuelMatch game, CardFonts fonts)
    {
        var face = piece.Card.Face();
        if (piece.Card.Kind == DuelKind.Creature)
        {
            face = face with
            {
                Attack = game.PowerOf(piece),
                Defense = game.ToughnessOf(piece),
            };
        }

        var art = Art(piece.Card);
        DeckCard.DrawFront(draw, pos, scale, face, art.Texture, art.Width, art.Height, fonts);
    }

    private void Play(DuelMatch game, string op, int hand = -1, int zone = -1, bool defense = false, bool monster = false, string choice = "", Func<bool>? apply = null)
    {
        if (networked)
        {
            if (wire == null || onMove == null || wire.Busy)
                return;
            if (!onMove(wire.Make(op, hand, zone, defense, monster, choice)))
                return;
            handPick = -1;
            return;
        }

        Act(apply?.Invoke() ?? false);
    }

    private bool Legal(DuelMatch game, string op, int hand = -1, int zone = -1, bool defense = false)
    {
        return game.Allows(new DuelMove { Seat = localSeat, Op = op, Hand = hand, Zone = zone, Defense = defense }, out _);
    }

    private void Act(bool ok)
    {
        handPick = -1;
        if (ok)
            notice = "";
        else if (match != null)
            notice = match.LastError;
    }

    private static (IDalamudTextureWrap? Texture, int Width, int Height) Art(DuelCard card)
    {
        return DeckArt.TryGet(card.Art, out var texture, out var width, out var height)
            ? (texture, width, height)
            : (null, 0, 0);
    }

    private void DrawTable(IDalamudTextureWrap? seal)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var rail = 16f * uiScale;
        draw.AddRectFilled(min, max, Color(WoodDeep), 10f);
        draw.PushClipRect(min, max, true);
        for (var y = min.Y + 3f; y < max.Y; y += 5f)
        {
            var shade = ((int)(y - min.Y) / 5) % 2 == 0 ? Rgb(0x5A, 0x3A, 0x24, 0x55) : Rgb(0x2A, 0x18, 0x10, 0x40);
            draw.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), Color(shade), 1.4f);
        }
        draw.PopClipRect();

        var matMin = min + new Vector2(rail, rail);
        var matMax = max - new Vector2(rail, rail);
        draw.AddRectFilled(matMin, matMax, Color(Rgb(0x2A, 0x18, 0x30)), 8f);
        draw.AddRectFilledMultiColor(
            matMin + new Vector2(3f, 3f),
            matMax - new Vector2(3f, 3f),
            Color(Rgb(0x3A, 0x24, 0x42)),
            Color(Rgb(0x32, 0x1E, 0x3A)),
            Color(Rgb(0x1C, 0x12, 0x24)),
            Color(Rgb(0x24, 0x16, 0x2C)));

        var midY = (matMin.Y + matMax.Y) * 0.5f;
        draw.AddRectFilled(new Vector2(matMin.X, midY - 18f * uiScale), new Vector2(matMax.X, midY + 18f * uiScale), Color(Rgb(0x12, 0x0C, 0x16, 0x66)));
        draw.AddLine(new Vector2(matMin.X + 10f, midY), new Vector2(matMax.X - 10f, midY), Color(Rgb(0xC9, 0xA1, 0x5A, 0x88)), 1.3f);

        draw.AddRect(matMin, matMax, Color(GoldDeep), 8f, ImDrawFlags.None, 1.6f);
        draw.AddRect(matMin + new Vector2(5f, 5f), matMax - new Vector2(5f, 5f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 6f, ImDrawFlags.None, 1f);
        DrawCorner(draw, matMin + new Vector2(8f, 8f), 1f, 1f);
        DrawCorner(draw, new Vector2(matMax.X - 8f, matMin.Y + 8f), -1f, 1f);
        DrawCorner(draw, new Vector2(matMin.X + 8f, matMax.Y - 8f), 1f, -1f);
        DrawCorner(draw, matMax - new Vector2(8f, 8f), -1f, -1f);

        var jewel = new Vector2((matMin.X + matMax.X) * 0.5f, midY);
        draw.AddCircleFilled(jewel, 16f * uiScale, Color(Rgb(0x1A, 0x10, 0x20)), 28);
        draw.AddCircle(jewel, 16f * uiScale, Color(Gold), 28, 1.4f);
        draw.AddCircle(jewel, 11f * uiScale, Color(GoldDeep), 28, 1f);
        if (seal != null)
            draw.AddImage(seal.Handle, jewel - new Vector2(9f, 9f) * uiScale, jewel + new Vector2(9f, 9f) * uiScale);

        DrawBrass(draw, min + new Vector2(8f, 8f));
        DrawBrass(draw, new Vector2(max.X - 8f, min.Y + 8f));
        DrawBrass(draw, new Vector2(min.X + 8f, max.Y - 8f));
        DrawBrass(draw, max - new Vector2(8f, 8f));
    }

    private static void DrawCorner(ImDrawListPtr draw, Vector2 at, float sx, float sy)
    {
        var arm = 22f;
        draw.AddLine(at, at + new Vector2(arm * sx, 0f), Color(Gold), 1.4f);
        draw.AddLine(at, at + new Vector2(0f, arm * sy), Color(Gold), 1.4f);
        draw.AddCircleFilled(at + new Vector2(8f * sx, 8f * sy), 2.2f, Color(Gold), 10);
    }

    private static void DrawBrass(ImDrawListPtr draw, Vector2 at)
    {
        draw.AddCircleFilled(at, 5.5f, Color(GoldDeep), 16);
        draw.AddCircle(at, 5.5f, Color(Gold), 16, 1.2f);
        draw.AddCircleFilled(at, 2f, Color(Rgb(0xF6, 0xE2, 0xB0)), 10);
    }

    private void DrawZonePlate(bool lit = false)
    {
        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(ImGui.GetContentRegionAvail().X, fieldRow);
        draw.AddRectFilled(min, max, Color(Rgb(0x10, 0x0C, 0x14, 0x55)), 7f);
        draw.AddRect(min, max, Color(lit ? Gold : Rgb(0xC9, 0xA1, 0x5A, 0x40)), 7f, ImDrawFlags.None, lit ? 2f : 1f);
    }

    private void DrawPile(ImDrawListPtr draw, Vector2 origin, int count, IDalamudTextureWrap? seal, CardFonts fonts, bool faceDown)
    {
        var scale = 28f * uiScale / DeckCard.Height;
        var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        draw.AddRect(origin, origin + size, Color(Rgb(0xC9, 0xA1, 0x5A, 0x66)), 2f, ImDrawFlags.None, 1f);
        if (count <= 0)
            return;

        var layers = Math.Min(3, count);
        for (var i = 0; i < layers; i++)
        {
            var at = origin + new Vector2(i * 1.2f, -i * 1.2f);
            if (faceDown)
                DeckCard.DrawBack(draw, at, scale, seal, fonts);
            else
            {
                draw.AddRectFilled(at, at + size, Color(Rgb(0x2A, 0x20, 0x30)), 2f);
                draw.AddRect(at, at + size, Color(Border), 2f, ImDrawFlags.None, 1f);
            }
        }
    }

    private void DrawSeatBar(DuelMatch game, int seat, CardFonts fonts, IDalamudTextureWrap? seal)
    {
        var side = game.Sides[seat];
        var height = 36f * uiScale;
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(width, height));
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(pos, pos + new Vector2(width, height), Color(Rgb(0x14, 0x0E, 0x18, 0xD0)), 8f);
        draw.AddRect(pos, pos + new Vector2(width, height), Color(Rgb(0xC9, 0xA1, 0x5A, 0x44)), 8f, ImDrawFlags.None, 1f);
        DrawPile(draw, pos + new Vector2(width - 54f * uiScale, 4f * uiScale), side.Deck.Count, seal, fonts, faceDown: true);
        DrawPile(draw, pos + new Vector2(width - 26f * uiScale, 4f * uiScale), side.Grave.Count, seal, fonts, faceDown: false);

        var x = pos.X + 10f * uiScale;
        var mid = pos.Y + height * 0.5f;
        draw.AddText(new Vector2(x, pos.Y + 9f * uiScale), Color(Gold), side.Name);
        x += ImGui.CalcTextSize(side.Name).X + 14f * uiScale;

        DrawHeartIcon(draw, new Vector2(x + 7f * uiScale, mid), 7f * uiScale, LifeRed);
        x += 18f * uiScale;
        draw.AddText(new Vector2(x, pos.Y + 9f * uiScale), Color(Ink), side.Life.ToString());
        x += ImGui.CalcTextSize(side.Life.ToString()).X + 14f * uiScale;

        DrawCardIcon(draw, new Vector2(x, mid), 7f * uiScale, Cream);
        x += 16f * uiScale;
        draw.AddText(new Vector2(x, pos.Y + 9f * uiScale), Color(InkSoft), side.Hand.Count.ToString());
        x += ImGui.CalcTextSize(side.Hand.Count.ToString()).X + 14f * uiScale;

        DrawDeckIcon(draw, new Vector2(x, mid), 7f * uiScale, GoldDeep);
        x += 18f * uiScale;
        draw.AddText(new Vector2(x, pos.Y + 9f * uiScale), Color(InkSoft), side.Deck.Count.ToString());
        x += ImGui.CalcTextSize(side.Deck.Count.ToString()).X + 14f * uiScale;

        DrawGraveIcon(draw, new Vector2(x, mid), 7f * uiScale, Mute);
        x += 16f * uiScale;
        draw.AddText(new Vector2(x, pos.Y + 9f * uiScale), Color(InkSoft), side.Grave.Count.ToString());
    }

    private void DrawEssenceBar(DuelMatch game, int seat)
    {
        var side = game.Sides[seat];
        var height = 20f * uiScale;
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(width, height));
        var draw = ImGui.GetWindowDrawList();
        var mid = pos.Y + height * 0.5f;
        var x = pos.X + 8f * uiScale;
        draw.AddText(new Vector2(x, pos.Y + 2f * uiScale), Color(GoldDeep), "Essence");
        x += ImGui.CalcTextSize("Essence").X + 10f * uiScale;
        for (var color = 0; color < side.Mana.Length; color++)
        {
            draw.AddCircleFilled(new Vector2(x, mid), 5.5f * uiScale, Color(ManaTint(color)), 16);
            draw.AddCircle(new Vector2(x, mid), 5.5f * uiScale, Color(GoldDeep), 16, 1f);
            x += 10f * uiScale;
            var count = side.Mana[color].ToString();
            draw.AddText(new Vector2(x, pos.Y + 2f * uiScale), Color(side.Mana[color] > 0 ? Ink : Mute), count);
            x += ImGui.CalcTextSize(count).X + 12f * uiScale;
        }
    }

    private void DrawPhaseStrip(DuelMatch game)
    {
        var height = 28f * uiScale;
        var pos = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.Dummy(new Vector2(width, height));
        var draw = ImGui.GetWindowDrawList();
        var mid = pos.Y + height * 0.5f;
        draw.AddCircleFilled(new Vector2(pos.X + 16f * uiScale, mid), 11f * uiScale, Color(Rgb(0x3A, 0x28, 0x1C)), 20);
        draw.AddCircle(new Vector2(pos.X + 16f * uiScale, mid), 11f * uiScale, Color(GoldDeep), 20, 1.2f);
        var turn = game.TurnNumber.ToString();
        var turnSize = ImGui.CalcTextSize(turn);
        draw.AddText(new Vector2(pos.X + 16f * uiScale - turnSize.X * 0.5f, mid - turnSize.Y * 0.5f), Color(Gold), turn);
        var turnName = game.Sides[game.Turn].Name + "'s turn";
        draw.AddText(new Vector2(pos.X + 34f * uiScale, pos.Y + 5f * uiScale), Color(Gold), turnName);
        var phase = game.PhaseName;
        var phaseSize = ImGui.CalcTextSize(phase);
        draw.AddText(new Vector2(pos.X + width - phaseSize.X - 8f * uiScale, pos.Y + 5f * uiScale), Color(Cream), phase);
        draw.AddLine(new Vector2(pos.X + 8f, pos.Y + height - 1f), new Vector2(pos.X + width - 8f, pos.Y + height - 1f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 1f);
    }

    private void DrawCasting(DuelMatch game, CardFonts fonts)
    {
        var waiting = game.Waiting;
        if (waiting == null)
            return;

        var height = Math.Max(54f, fieldRow * 0.42f);
        var scale = height / DeckCard.Height;
        var size = new Vector2(DeckCard.Width * scale, height);
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - size.X) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);

        var pos = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        if (ImGui.IsItemHovered())
        {
            hoverCard = waiting.Card;
            hoverPiece = null;
            hoverBack = false;
        }

        var draw = ImGui.GetWindowDrawList();
        var art = Art(waiting.Card);
        DeckCard.DrawFront(draw, pos, scale, waiting.Card.Face(), art.Texture, art.Width, art.Height, fonts);
        draw.AddRect(pos - new Vector2(3f, 3f), pos + size + new Vector2(3f, 3f), Color(Gold), 5f, ImDrawFlags.None, 1.6f);
    }

    private void DrawRowMark(bool lands)
    {
        var height = 16f * uiScale;
        var pos = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, height));
        var draw = ImGui.GetWindowDrawList();
        var at = pos + new Vector2(12f * uiScale, height * 0.5f);
        if (lands)
            DrawDeckIcon(draw, at, 6f * uiScale, GoldDeep);
        else
            DrawCreatureIcon(draw, at, 6f * uiScale, Cream);
    }

    private static void DrawTapMark(ImDrawListPtr draw, Vector2 pos, Vector2 size)
    {
        var at = pos + new Vector2(size.X - 12f, 12f);
        draw.AddCircle(at, 7f, Color(Gold), 16, 1.4f);
        draw.AddLine(at + new Vector2(-3f, 2f), at + new Vector2(3f, -2f), Color(Gold), 1.4f);
    }

    private static void DrawStatBadge(ImDrawListPtr draw, Vector2 pos, Vector2 size, int power, int toughness, bool attacking, bool blocking, bool sick)
    {
        var text = power + "/" + toughness;
        var textSize = ImGui.CalcTextSize(text);
        var badge = new Vector2(textSize.X + 10f, textSize.Y + 4f);
        var at = pos + new Vector2(size.X - badge.X - 4f, size.Y - badge.Y - 4f);
        draw.AddRectFilled(at, at + badge, Color(Rgb(0x12, 0x0E, 0x17, 0xDD)), 4f);
        draw.AddRect(at, at + badge, Color(attacking ? Gold : Border), 4f, ImDrawFlags.None, 1.1f);
        draw.AddText(at + new Vector2(5f, 2f), Color(Ink), text);
        if (attacking)
            draw.AddText(pos + new Vector2(4f, 3f), Color(Gold), "ATK");
        if (blocking)
            draw.AddText(pos + new Vector2(4f, 3f), Color(Rgb(0x7E, 0xB0, 0xD4)), "BLK");
        if (sick)
            draw.AddText(pos + new Vector2(4f, size.Y - textSize.Y - 6f), Color(Mute), "SICK");
    }

    private static void DrawHeartIcon(ImDrawListPtr draw, Vector2 at, float r, Vector4 color)
    {
        var ink = Color(color);
        draw.AddCircleFilled(at + new Vector2(-r * 0.35f, -r * 0.15f), r * 0.42f, ink, 12);
        draw.AddCircleFilled(at + new Vector2(r * 0.35f, -r * 0.15f), r * 0.42f, ink, 12);
        draw.AddTriangleFilled(at + new Vector2(-r * 0.72f, 0f), at + new Vector2(r * 0.72f, 0f), at + new Vector2(0f, r * 0.85f), ink);
    }

    private static void DrawCardIcon(ImDrawListPtr draw, Vector2 at, float r, Vector4 color)
    {
        draw.AddRect(at - new Vector2(r * 0.55f, r * 0.8f), at + new Vector2(r * 0.55f, r * 0.8f), Color(color), 1.5f, ImDrawFlags.None, 1.3f);
    }

    private static void DrawDeckIcon(ImDrawListPtr draw, Vector2 at, float r, Vector4 color)
    {
        var ink = Color(color);
        draw.AddRect(at - new Vector2(r * 0.7f, r * 0.55f), at + new Vector2(r * 0.35f, r * 0.75f), ink, 1f, ImDrawFlags.None, 1.2f);
        draw.AddRect(at - new Vector2(r * 0.35f, r * 0.75f), at + new Vector2(r * 0.7f, r * 0.55f), ink, 1f, ImDrawFlags.None, 1.2f);
    }

    private static void DrawGraveIcon(ImDrawListPtr draw, Vector2 at, float r, Vector4 color)
    {
        var ink = Color(color);
        draw.AddRectFilled(at + new Vector2(-r * 0.55f, -r * 0.15f), at + new Vector2(r * 0.55f, r * 0.8f), ink, 1.5f);
        draw.AddCircleFilled(at + new Vector2(0f, -r * 0.15f), r * 0.55f, ink, 12);
    }

    private static void DrawCreatureIcon(ImDrawListPtr draw, Vector2 at, float r, Vector4 color)
    {
        var ink = Color(color);
        draw.AddCircleFilled(at + new Vector2(0f, -r * 0.25f), r * 0.38f, ink, 12);
        draw.AddTriangleFilled(at + new Vector2(-r * 0.7f, r * 0.75f), at + new Vector2(r * 0.7f, r * 0.75f), at + new Vector2(0f, -r * 0.05f), ink);
    }

    private static Vector4 ManaTint(int color) => color switch
    {
        0 => Rgb(0xF2, 0xE6, 0xC4),
        1 => Rgb(0x6A, 0xA4, 0xD8),
        2 => Rgb(0x6A, 0x5A, 0x72),
        3 => Rgb(0xD4, 0x6A, 0x4A),
        _ => Rgb(0x6A, 0xA8, 0x62),
    };

    private static void DrawChassis(Vector2 origin, Vector2 size, CardFonts fonts, IDalamudTextureWrap? seal)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = origin + size;
        var screen = CardFace.ScreenScale;
        draw.AddRectFilled(origin + new Vector2(4f, 8f), max + new Vector2(4f, 8f), Color(new Vector4(0f, 0f, 0f, 0.35f)), 16f);
        draw.AddRectFilled(origin, max, Color(Chassis), 16f);
        draw.AddRectFilledMultiColor(
            origin + new Vector2(8f, 8f),
            max - new Vector2(8f, 8f),
            Color(Plum),
            Color(Rgb(0x2A, 0x1E, 0x32)),
            Color(PlumDeep),
            Color(Rgb(0x14, 0x10, 0x1A)));
        draw.AddRect(origin, max, Color(Border), 16f, ImDrawFlags.None, 2.2f);
        draw.AddRect(origin + new Vector2(8f, 8f), max - new Vector2(8f, 8f), Color(Rgb(0xC9, 0xA1, 0x5A, 0x55)), 12f, ImDrawFlags.None, 1.1f);

        var lens = origin + new Vector2(36f, 36f) * screen;
        draw.AddCircleFilled(lens, 18f * screen, Color(Rgb(0x1A, 0x12, 0x20)), 32);
        draw.AddCircle(lens, 19f * screen, Color(GoldDeep), 32, 1.8f);
        if (seal != null)
            draw.AddImageRounded(seal.Handle, lens - new Vector2(14f, 14f) * screen, lens + new Vector2(14f, 14f) * screen, Vector2.Zero, Vector2.One, 0xFFFFFFFF, 14f * screen);

        using (fonts.Name.Push())
            draw.AddText(ImGui.GetFont(), 24f * screen, origin + new Vector2(64f, 16f) * screen, Color(Gold), "PETODEX");
        using (fonts.Ui.Push())
            draw.AddText(ImGui.GetFont(), 13f * screen, origin + new Vector2(66f, 44f) * screen, Color(GoldDeep), "DUEL");
        draw.AddLine(origin + new Vector2(22f, 68f) * screen, new Vector2(max.X - 22f * screen, origin.Y + 68f * screen), Color(Rgb(0xC9, 0xA1, 0x5A, 0x88)), 1.2f);
    }

    private static void DrawClose(Vector2 origin, Vector2 size, CardFonts fonts, ref bool open)
    {
        var draw = ImGui.GetWindowDrawList();
        var screen = CardFace.ScreenScale;
        var at = origin + new Vector2(size.X - 28f * screen, 28f * screen);
        var hit = new Vector2(12f, 12f) * screen;
        var hovered = ImGui.IsMouseHoveringRect(at - hit, at + hit);
        draw.AddCircle(at, 11f * screen, Color(hovered ? Gold : Border), 20, 1.3f);
        CardFace.DrawCloseMark(draw, at, 9f * screen, Color(hovered ? Cream : InkSoft));

        ImGui.SetCursorScreenPos(at - hit);
        if (ImGui.InvisibleButton("##duel-close", hit * 2f))
            open = false;
    }

    private static void Drag(Vector2 origin, Vector2 size)
    {
        var screen = CardFace.ScreenScale;
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##duel-drag", new Vector2(size.X - 52f * screen, 64f * screen));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private static bool ThemedButton(string label, Vector2 size, bool primary, bool enabled = true)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        if (size.X < 0f)
            size.X = ImGui.GetContentRegionAvail().X;
        var clicked = ImGui.InvisibleButton("##duel-" + label, size);
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        var fill = !enabled
            ? Rgb(0x24, 0x1E, 0x28)
            : primary
                ? held ? Cream : hovered ? Rgb(0xF6, 0xDC, 0xB4) : Cream
                : held ? Rgb(0x68, 0x50, 0x3A) : hovered ? Rgb(0x52, 0x40, 0x5C) : Rgb(0x3B, 0x2F, 0x44);
        draw.AddRectFilled(pos, pos + size, Color(fill), 8f);
        draw.AddRect(pos, pos + size, Color(!enabled ? Rgb(0x4A, 0x40, 0x48) : primary ? GoldDeep : Border), 8f, ImDrawFlags.None, 1.2f);
        var text = label.Contains("##", StringComparison.Ordinal) ? label[..label.IndexOf("##", StringComparison.Ordinal)] : label;
        var textSize = ImGui.CalcTextSize(text);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(!enabled ? Mute : primary ? CreamInk : Ink), text);
        return enabled && clicked;
    }

    private static bool Pick(string label, Vector2 size, bool selected)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##pick-" + label, size);
        var hovered = ImGui.IsItemHovered();
        var fill = selected ? Rgb(0x4A, 0x34, 0x28) : hovered ? Rgb(0x2A, 0x20, 0x30) : Rgb(0x18, 0x13, 0x1E);
        draw.AddRectFilled(pos, pos + size, Color(fill), 8f);
        draw.AddRect(pos, pos + size, Color(selected ? Gold : Border), 8f, ImDrawFlags.None, 1.2f);
        var text = label.Contains("##", StringComparison.Ordinal) ? label[..label.IndexOf("##", StringComparison.Ordinal)] : label;
        var textSize = ImGui.CalcTextSize(text);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(selected ? Gold : InkSoft), text);
        return clicked;
    }

    private static void Caption(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, GoldDeep);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    private static string PreviewCost(DuelCard card)
    {
        if (card.Kind == DuelKind.Land && card.LandColor != null)
            return "Adds one " + ManaNames.Of(card.LandColor.Value) + " essence.";
        if (card.Cost.Total == 0)
            return "No cost.";
        return "Cost: " + card.Cost.Words();
    }

    private static Vector4 Rgb(byte r, byte g, byte b, byte a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
