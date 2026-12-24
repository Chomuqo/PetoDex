using System;
using System.Collections.Generic;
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

    private DuelMatch? match;
    private bool networked;
    private DuelWire? wire;
    private Action? onChallenge;
    private Action? onAccept;
    private Action? onDecline;
    private Func<DuelMove, bool>? onMove;
    private string youKey = "shia";
    private string foeKey = "cecilia";
    private int localSeat;
    private int handPick = -1;
    private int monsterPick = -1;
    private int spellPick = -1;
    private float aiWait;
    private string notice = "";
    private bool placed;
    private bool arenaPlaced;
    private float fieldScale = 0.22f;
    private float handScale = 0.26f;
    private float uiScale = 1f;
    private float leftWidth = 168f;
    private float rightWidth = 220f;
    private DuelCard? hoverCard;
    private DuelPiece? hoverPiece;
    private bool hoverBack;

    public void Draw(ref bool open, CardFonts fonts, IDalamudTextureWrap? seal, DuelWire? net, Action challenge, Action accept, Action decline, Func<DuelMove, bool> move)
    {
        wire = net;
        onChallenge = challenge;
        onAccept = accept;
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

        var origin = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        if (match != null && !arenaPlaced)
        {
            ImGui.SetWindowSize(new Vector2(wide, tall));
            arenaPlaced = true;
        }

        DrawChassis(origin, size, fonts, seal);
        using (fonts.Ui.Push())
        {
            ImGui.SetCursorPos(new Vector2(22f, 78f) * screen);
            ImGui.BeginChild("##duel-body", new Vector2(size.X - 44f * screen, size.Y - 100f * screen), false, ImGuiWindowFlags.NoBackground);
            try
            {
                var avail = ImGui.GetContentRegionAvail();
                uiScale = Math.Clamp(MathF.Min(avail.X / 1100f, avail.Y / 760f), 1f, 2.2f);
                ImGui.SetWindowFontScale(uiScale);
                MeasureScale();
                if (match == null)
                    DrawLobby();
                else
                    DrawMatch(fonts, seal);
                ImGui.SetWindowFontScale(1f);
            }
            finally
            {
                ImGui.EndChild();
            }
        }

        Drag(origin, size);
        DrawClose(origin, size, fonts, ref open);
        if (!open)
            Close();
        ImGui.End();
    }

    private void MeasureScale()
    {
        var avail = ImGui.GetContentRegionAvail();
        leftWidth = 168f * uiScale;
        rightWidth = Math.Clamp(avail.X * 0.22f, 190f * uiScale, 340f * uiScale);
        var center = Math.Max(220f, avail.X - leftWidth - rightWidth - 16f * uiScale);

        var handCount = Math.Max(1, match?.Sides[localSeat].Hand.Count ?? 5);
        var line = ImGui.GetTextLineHeightWithSpacing();
        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var stat = 14f * uiScale + spacing;
        var chrome = match == null
            ? 140f * uiScale
            : line * 3f + 64f * uiScale + stat * 4f + spacing * 6f + 18f * uiScale;
        var body = Math.Max(160f, avail.Y - chrome);
        var spellShare = 0.58f;
        var fieldUnits = 2f + 2f * spellShare;
        var handUnits = 1.15f;
        var unit = body / (fieldUnits + handUnits);

        var fieldByHeight = unit / DeckCard.Height;
        var fieldByWidth = (center - 28f * uiScale) / (5f * DeckCard.Width);
        fieldScale = Math.Clamp(MathF.Min(fieldByHeight, fieldByWidth), 0.10f, 1.6f);

        var handByHeight = unit * handUnits / DeckCard.Height;
        var handByWidth = (center - 20f * uiScale) / (handCount * DeckCard.Width);
        handScale = Math.Clamp(MathF.Min(handByHeight, handByWidth), 0.10f, 1.8f);
    }

    public void Close()
    {
        if (networked)
            onDecline?.Invoke();
        match = null;
        networked = false;
        handPick = -1;
        monsterPick = -1;
        spellPick = -1;
        notice = "";
        hoverCard = null;
        hoverPiece = null;
        hoverBack = false;
    }

    private void DrawLobby()
    {
        var width = Math.Min(420f * uiScale, ImGui.GetContentRegionAvail().X);
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - width) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);
        ImGui.BeginChild("##duel-lobby", new Vector2(width, 0f), false, ImGuiWindowFlags.NoBackground);
        try
        {
            Caption("PAIR");
            if (wire != null && wire.Notice.Length > 0)
                ImGui.TextColored(Mute, wire.Notice);
            else
                ImGui.TextColored(Mute, "Challenge the player you are paired with.");
            ImGui.Dummy(new Vector2(0f, 8f));

            if (wire?.Incoming == true)
            {
                if (ThemedButton("Accept duel", new Vector2(-1f, 34f * uiScale), primary: true))
                    onAccept?.Invoke();
                if (ThemedButton("Decline", new Vector2(-1f, 32f * uiScale), primary: false))
                    onDecline?.Invoke();
            }
            else if (wire?.Waiting == true)
            {
                if (ThemedButton("Cancel challenge", new Vector2(-1f, 32f * uiScale), primary: false))
                    onDecline?.Invoke();
            }
            else if (ThemedButton("Challenge partner", new Vector2(-1f, 34f * uiScale), primary: true))
            {
                onChallenge?.Invoke();
            }

            ImGui.Dummy(new Vector2(0f, 16f));
            Caption("PRACTICE");
            ImGui.TextColored(Mute, "Local game only. The other seat is a practice opponent.");
            ImGui.Dummy(new Vector2(0f, 8f));
            ImGui.TextColored(InkSoft, "Your deck");
            DeckPick("you", ref youKey);
            ImGui.Dummy(new Vector2(0f, 8f));
            ImGui.TextColored(InkSoft, "Opponent deck");
            DeckPick("foe", ref foeKey);
            ImGui.Dummy(new Vector2(0f, 12f));
            if (ThemedButton("Start duel", new Vector2(-1f, 34f * uiScale), primary: true))
            {
                match = DuelMatch.Start(DuelDeck.Practice(youKey), DuelDeck.Practice(foeKey), Environment.TickCount);
                networked = false;
                localSeat = 0;
                handPick = -1;
                monsterPick = -1;
                spellPick = -1;
                notice = "";
                aiWait = 0.4f;
            }
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private void DeckPick(string id, ref string key)
    {
        var width = (ImGui.GetContentRegionAvail().X - 8f) * 0.5f;
        if (Pick("Shia##" + id, new Vector2(width, 30f * uiScale), key == "shia"))
            key = "shia";
        ImGui.SameLine(0f, 8f);
        if (Pick("Cecilia##" + id, new Vector2(width, 30f * uiScale), key == "cecilia"))
            key = "cecilia";
    }

    private void DrawMatch(CardFonts fonts, IDalamudTextureWrap? seal)
    {
        var game = match!;
        if (!networked)
            TickAi(game);
        hoverCard = null;
        hoverPiece = null;
        hoverBack = false;

        var height = ImGui.GetContentRegionAvail().Y;
        ImGui.BeginChild("##duel-left", new Vector2(leftWidth, height), false, ImGuiWindowFlags.NoBackground);
        DrawActions(game);
        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * uiScale);
        var center = Math.Max(220f, ImGui.GetContentRegionAvail().X - rightWidth - 8f * uiScale);
        ImGui.BeginChild("##duel-center", new Vector2(center, height), false, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar);
        var foe = 1 - localSeat;
        ImGui.TextColored(Gold, game.Sides[foe].Name + "   LP " + game.Sides[foe].Life + "   hand " + game.Sides[foe].Hand.Count + "   deck " + game.Sides[foe].Deck.Count);
        DrawRow(game, foe, monsters: true, fonts, seal, hidden: true);
        DrawRow(game, foe, monsters: false, fonts, seal, hidden: true);

        ImGui.Dummy(new Vector2(0f, 6f));
        ImGui.TextColored(Gold, "Turn " + game.TurnNumber + "   " + game.Sides[game.Turn].Name + "   " + game.Phase);
        if (game.Winner != null)
            ImGui.TextColored(Gold, game.Sides[game.Winner.Value].Name + " wins.");
        if (notice.Length > 0)
            ImGui.TextColored(Mute, notice);
        else if (networked && wire != null && wire.Notice.Length > 0)
            ImGui.TextColored(Mute, wire.Notice);
        if (game.LastError.Length > 0)
            ImGui.TextColored(Rgb(0xE0, 0x8A, 0x8A), game.LastError);

        DrawLog(game);

        ImGui.Dummy(new Vector2(0f, 6f));
        DrawRow(game, localSeat, monsters: false, fonts, seal, hidden: false);
        DrawRow(game, localSeat, monsters: true, fonts, seal, hidden: false);
        ImGui.TextColored(Gold, game.Sides[localSeat].Name + "   LP " + game.Sides[localSeat].Life + "   deck " + game.Sides[localSeat].Deck.Count);
        DrawHand(game, fonts, seal);
        ImGui.EndChild();

        ImGui.SameLine(0f, 8f * uiScale);
        ImGui.BeginChild("##duel-right", new Vector2(rightWidth, height), false, ImGuiWindowFlags.NoBackground);
        DrawPreview(game, fonts, seal);
        ImGui.EndChild();
    }

    private void TickAi(DuelMatch game)
    {
        var aiTurn = game.Winner == null && (game.Prompt?.Seat == 1 || (game.Prompt == null && game.Turn == 1));
        if (!aiTurn)
            return;

        aiWait -= ImGui.GetIO().DeltaTime;
        if (aiWait > 0f)
            return;

        DuelAi.Act(game);
        aiWait = 0.45f;
        notice = "";
    }

    private void DrawRow(DuelMatch game, int seat, bool monsters, CardFonts fonts, IDalamudTextureWrap? seal, bool hidden)
    {
        var zones = monsters ? game.Sides[seat].Monsters : game.Sides[seat].Spells;
        var scale = monsters ? fieldScale : fieldScale * 0.58f;
        var size = new Vector2(DeckCard.Width * scale, DeckCard.Height * scale);
        var gap = Math.Max(6f, 10f * uiScale);
        var row = size.X * 5f + gap * 4f;
        var pad = Math.Max(0f, (ImGui.GetContentRegionAvail().X - row) * 0.5f);
        if (pad > 0f)
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + pad);
        for (var zone = 0; zone < zones.Length; zone++)
        {
            if (zone > 0)
                ImGui.SameLine(0f, gap);

            ImGui.BeginGroup();
            var pos = ImGui.GetCursorScreenPos();
            var picked = monsters ? monsterPick == zone && seat == localSeat : spellPick == zone && seat == localSeat;
            if (ImGui.InvisibleButton((monsters ? "##m" : "##s") + seat + "-" + zone, size) && seat == localSeat)
            {
                if (monsters)
                {
                    monsterPick = zone;
                    spellPick = -1;
                    handPick = -1;
                }
                else
                {
                    spellPick = zone;
                    monsterPick = -1;
                    handPick = -1;
                }
            }

            var hovered = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();
            var piece = zones[zone];
            if (hovered && piece != null)
            {
                hoverPiece = piece;
                hoverCard = piece.Card;
                hoverBack = !piece.FaceUp && seat != localSeat;
            }
            if (piece == null)
            {
                draw.AddRect(pos, pos + size, ImGui.ColorConvertFloat4ToU32(Border), 4f);
            }
            else if (!piece.FaceUp && (hidden || seat != localSeat))
            {
                DeckCard.DrawBack(draw, pos, scale, seal, fonts);
            }
            else
            {
                DrawPiece(draw, pos, scale, piece, game, fonts);
            }

            if (picked)
                draw.AddRect(pos - new Vector2(2f, 2f), pos + size + new Vector2(2f, 2f), ImGui.ColorConvertFloat4ToU32(Gold), 4f, ImDrawFlags.None, 2f);

            if (piece != null && piece.FaceUp && piece.Card.Kind == DuelKind.Monster)
                ImGui.TextColored(Mute, (piece.Defense ? "DEF " : "ATK ") + (piece.Defense ? game.DefenseOf(piece) : game.AttackOf(piece)));
            else
                ImGui.Dummy(new Vector2(size.X, 14f * uiScale));
            ImGui.EndGroup();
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
            scale = Math.Clamp(MathF.Min(handScale, fit), 0.12f, 1.8f);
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
            if (ImGui.InvisibleButton("##hand-" + i, size))
            {
                handPick = i;
                monsterPick = -1;
                spellPick = -1;
            }

            if (ImGui.IsItemHovered())
            {
                hoverCard = hand[i];
                hoverPiece = null;
                hoverBack = false;
            }

            var art = Art(hand[i]);
            DeckCard.DrawFront(ImGui.GetWindowDrawList(), pos, scale, hand[i].Face(), art.Texture, art.Width, art.Height, fonts);
            if (handPick == i)
                ImGui.GetWindowDrawList().AddRect(pos - new Vector2(2f, 2f), pos + size + new Vector2(2f, 2f), ImGui.ColorConvertFloat4ToU32(Gold), 4f, ImDrawFlags.None, 2f);
            ImGui.EndGroup();
        }
    }

    private void DrawActions(DuelMatch game)
    {
        var button = new Vector2(-1f, 32f * uiScale);
        Caption("ACTIONS");
        ImGui.Dummy(new Vector2(0f, 6f * uiScale));

        if (networked && wire?.Busy == true)
            ImGui.TextColored(Mute, "Sending…");
        else if (game.Prompt != null && game.Prompt.Seat == localSeat)
        {
            ImGui.TextColored(Gold, game.Prompt.Text);
            foreach (var choice in game.Prompt.Choices)
            {
                var id = choice.Id;
                if (ThemedButton(choice.Label + "##" + id, button, primary: false))
                    Play(game, "choose", choice: id, apply: () => game.Choose(id));
            }

            ImGui.Dummy(new Vector2(0f, 8f * uiScale));
        }
        else if (game.Winner == null && (game.Turn == localSeat || game.Prompt?.Seat == localSeat))
        {
            if (handPick >= 0 && handPick < game.Sides[localSeat].Hand.Count)
            {
                var card = game.Sides[localSeat].Hand[handPick];
                var hand = handPick;
                ImGui.TextColored(Ink, card.Title);
                if (card.Kind == DuelKind.Monster && ThemedButton("Summon ATK", button, primary: true))
                    Play(game, "summon", hand, apply: () => game.NormalSummon(hand, false));
                if (card.Kind == DuelKind.Monster && ThemedButton("Summon DEF", button, primary: false))
                    Play(game, "summon", hand, defense: true, apply: () => game.NormalSummon(hand, true));
                if (ThemedButton("Set", button, primary: false))
                    Play(game, "set", hand, apply: () => game.SetFromHand(hand));
                if (card.Kind == DuelKind.Spell && ThemedButton("Activate", button, primary: true))
                    Play(game, "activateHand", hand, apply: () => game.ActivateHand(hand));
                ImGui.Dummy(new Vector2(0f, 8f * uiScale));
            }

            if (monsterPick >= 0 && game.Sides[localSeat].Monsters[monsterPick] != null)
            {
                var zone = monsterPick;
                if (game.Phase == DuelPhase.Battle && ThemedButton("Attack", button, primary: true))
                    Play(game, "attack", zone: zone, apply: () => game.Attack(zone));
                if (ThemedButton("Change position", button, primary: false))
                    Play(game, "position", zone: zone, apply: () => game.ChangePosition(zone));
                if (ThemedButton("Monster effect", button, primary: false))
                    Play(game, "activateField", zone: zone, monster: true, apply: () => game.ActivateField(true, zone));
                ImGui.Dummy(new Vector2(0f, 8f * uiScale));
            }

            if (spellPick >= 0 && game.Sides[localSeat].Spells[spellPick] != null && ThemedButton("Activate set card", button, primary: true))
            {
                var zone = spellPick;
                Play(game, "activateField", zone: zone, apply: () => game.ActivateField(false, zone));
            }

            if (game.Turn == localSeat && game.Phase == DuelPhase.Main && ThemedButton("Battle Phase", button, primary: false))
                Play(game, "battle", apply: () => game.EnterBattle());
            if (game.Turn == localSeat && ThemedButton("Fusion Summon", button, primary: false))
                Play(game, "fusion", apply: () => game.FusionSummon());
            if (game.Turn == localSeat && ThemedButton("End turn", button, primary: true))
                Play(game, "end", apply: () => game.EndTurn());
        }
        else if (networked && game.Winner == null)
        {
            ImGui.TextColored(Mute, "Waiting for the other player.");
        }

        ImGui.Dummy(new Vector2(0f, 8f * uiScale));
        if (ThemedButton("Leave duel", button, primary: false))
            Close();
    }

    private void DrawPreview(DuelMatch game, CardFonts fonts, IDalamudTextureWrap? seal)
    {
        Caption("PREVIEW");
        var card = hoverCard;
        var piece = hoverPiece;
        var back = hoverBack;

        if (card == null && handPick >= 0 && handPick < game.Sides[localSeat].Hand.Count)
            card = game.Sides[localSeat].Hand[handPick];
        else if (card == null && monsterPick >= 0)
            piece = game.Sides[localSeat].Monsters[monsterPick];
        else if (card == null && spellPick >= 0)
            piece = game.Sides[localSeat].Spells[spellPick];

        if (piece != null)
        {
            card = piece.Card;
            back = !piece.FaceUp && piece.Owner != localSeat;
        }

        if (card == null)
        {
            ImGui.TextColored(Mute, "Hover a card.");
            return;
        }

        var avail = ImGui.GetContentRegionAvail();
        var textReserve = Math.Clamp(avail.Y * 0.42f, 140f * uiScale, avail.Y * 0.55f);
        var scale = Math.Clamp(MathF.Min((avail.X - 8f) / DeckCard.Width, (avail.Y - textReserve) / DeckCard.Height), 0.16f, 1.8f);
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
        if (piece != null && card.Kind == DuelKind.Monster)
        {
            face = face with
            {
                Attack = game.AttackOf(piece),
                Defense = game.DefenseOf(piece),
            };
        }

        var art = Art(card);
        DeckCard.DrawFront(draw, pos, scale, face, art.Texture, art.Width, art.Height, fonts);

        ImGui.Dummy(new Vector2(0f, 8f * uiScale));
        ImGui.TextColored(Gold, card.Title);
        var stats = card.Kind == DuelKind.Monster
            ? card.TypeLine + "   ATK " + face.Attack + "   DEF " + face.Defense
            : card.TypeLine;
        ImGui.TextColored(Mute, stats);
        ImGui.Dummy(new Vector2(0f, 4f * uiScale));
        ImGui.BeginChild("##duel-preview-text", new Vector2(0f, 0f), false, ImGuiWindowFlags.NoBackground);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
        ImGui.TextColored(Ink, string.IsNullOrWhiteSpace(card.Text) ? "No effect text." : card.Text);
        ImGui.PopTextWrapPos();
        ImGui.EndChild();
    }

    private void DrawLog(DuelMatch game)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Screen);
        ImGui.PushStyleColor(ImGuiCol.Border, Border);
        ImGui.BeginChild("##duel-log", new Vector2(0f, 64f * uiScale), true);
        var start = Math.Max(0, game.Log.Count - 8);
        for (var i = start; i < game.Log.Count; i++)
            ImGui.TextColored(Mute, game.Log[i]);
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
    }

    private void DrawPiece(ImDrawListPtr draw, Vector2 pos, float scale, DuelPiece piece, DuelMatch game, CardFonts fonts)
    {
        var face = piece.Card.Face();
        if (piece.Card.Kind == DuelKind.Monster)
        {
            face = face with
            {
                Attack = game.AttackOf(piece),
                Defense = game.DefenseOf(piece),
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
            onMove(wire.Make(op, hand, zone, defense, monster, choice));
            handPick = -1;
            return;
        }

        Act(apply?.Invoke() ?? false);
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
        using (fonts.Ui.Push())
        {
            const string mark = "×";
            var text = ImGui.CalcTextSize(mark);
            draw.AddText(at - text * 0.5f, Color(hovered ? Cream : InkSoft), mark);
        }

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

    private static bool ThemedButton(string label, Vector2 size, bool primary)
    {
        var draw = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        if (size.X < 0f)
            size.X = ImGui.GetContentRegionAvail().X;
        var clicked = ImGui.InvisibleButton("##duel-" + label, size);
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        var fill = primary
            ? held ? Cream : hovered ? Rgb(0xF6, 0xDC, 0xB4) : Cream
            : held ? Rgb(0x68, 0x50, 0x3A) : hovered ? Rgb(0x52, 0x40, 0x5C) : Rgb(0x3B, 0x2F, 0x44);
        draw.AddRectFilled(pos, pos + size, Color(fill), 8f);
        draw.AddRect(pos, pos + size, Color(primary ? GoldDeep : Border), 8f, ImDrawFlags.None, 1.2f);
        var text = label.Contains("##", StringComparison.Ordinal) ? label[..label.IndexOf("##", StringComparison.Ordinal)] : label;
        var textSize = ImGui.CalcTextSize(text);
        draw.AddText(pos + (size - textSize) * 0.5f, Color(primary ? CreamInk : Ink), text);
        return clicked;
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

    private static Vector4 Rgb(byte r, byte g, byte b, byte a = 255)
    {
        return new Vector4(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    private static uint Color(Vector4 color) => ImGui.GetColorU32(color);
}
