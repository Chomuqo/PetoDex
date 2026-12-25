namespace PetoDex;

internal sealed class DuelWire
{
    public DuelMatch? Match { get; private set; }
    public int LocalSeat { get; private set; }
    public int Applied { get; private set; }
    public bool Incoming { get; private set; }
    public bool Waiting { get; private set; }
    public bool Seated { get; private set; }
    public bool Busy { get; set; }
    public string Notice { get; set; } = "";
    public string Partner { get; set; } = "";
    public string Code { get; set; } = "";
    public bool InLobby => Code.Length > 0 || Seated || Waiting;

    public bool Live => Match != null;

    public void Clear(string notice = "")
    {
        Match = null;
        Applied = 0;
        Incoming = false;
        Waiting = false;
        Seated = false;
        Busy = false;
        Code = "";
        Notice = notice;
    }

    public void ReadLobby(PairingClient.DuelTable table)
    {
        Incoming = table.Incoming;
        Waiting = table.Waiting;
        Seated = table.Seated;
        LocalSeat = table.Seat;
        Code = table.Code ?? "";
        if (table.Partner != null && table.Partner.CardName.Length > 0)
            Partner = table.Partner.CardName;
        if (table.Status == "idle" && Match != null)
            Clear("The other player left the duel.");
        else if (table.Status == "lobby" && !table.Seated && Code.Length > 0)
            Notice = "Give this code to the other player.";
        else if (table.Status == "lobby" && !table.Seated)
            Notice = "Lobby code expired. Start a new online duel.";
        else if (table.Status == "lobby")
            Notice = "Both seats are filled. Starting the duel.";
    }

    public bool Start(PairingClient.DuelTable table)
    {
        if (table.Status != "active")
            return false;

        if (Match == null)
        {
            Match = DuelMatch.Start(
                DuelDeck.Practice(DuelDeck.KeyOrShia(table.HostDeck)),
                DuelDeck.Practice(DuelDeck.KeyOrShia(table.GuestDeck)),
                table.Seed);
            LocalSeat = table.Seat;
            Applied = 0;
            Incoming = false;
            Waiting = false;
            Notice = "";
        }

        foreach (var move in table.Actions)
        {
            if (move.Seq <= Applied)
                continue;
            if (move.Seq != Applied + 1 || Match == null)
            {
                Clear("The duel fell out of sync.");
                return false;
            }

            if (!Match.Allows(move, out var refused))
            {
                Notice = refused.Length > 0 ? refused : "That move was refused.";
                Applied = move.Seq;
                continue;
            }

            if (!move.Apply(Match))
            {
                Clear("The duel fell out of sync.");
                return false;
            }

            Applied = move.Seq;
            if (Notice.Length > 0 && Notice != "Could not reach the duel.")
                Notice = "";
        }

        return true;
    }

    public DuelMove Make(string op, int hand = -1, int zone = -1, bool defense = false, bool monster = false, string choice = "")
    {
        return new DuelMove
        {
            Seq = Applied + 1,
            Seat = LocalSeat,
            Op = op,
            Hand = hand,
            Zone = zone,
            Defense = defense,
            Monster = monster,
            Choice = choice,
        };
    }
}
