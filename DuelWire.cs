namespace PetoDex;

internal sealed class DuelWire
{
    public DuelMatch? Match { get; private set; }
    public int LocalSeat { get; private set; }
    public int Applied { get; private set; }
    public bool Incoming { get; private set; }
    public bool Waiting { get; private set; }
    public bool Busy { get; set; }
    public string Notice { get; set; } = "";
    public string Partner { get; set; } = "";

    public bool Live => Match != null;

    public void Clear(string notice = "")
    {
        Match = null;
        Applied = 0;
        Incoming = false;
        Waiting = false;
        Busy = false;
        Notice = notice;
    }

    public void ReadLobby(PairingClient.DuelTable table)
    {
        Incoming = table.Incoming;
        Waiting = table.Waiting;
        LocalSeat = table.Seat;
        if (table.Status == "idle" && Match != null)
            Clear("The other player left the duel.");
        else if (table.Status == "invited" && table.Incoming)
            Notice = (Partner.Length > 0 ? Partner : "Your partner") + " challenged you.";
        else if (table.Status == "invited" && table.Waiting)
            Notice = "Waiting for them to accept.";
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
            if (move.Seq != Applied + 1 || Match == null || !move.Apply(Match))
            {
                Clear("The duel fell out of sync.");
                return false;
            }

            Applied = move.Seq;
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
