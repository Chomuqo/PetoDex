using System.Text.Json;

namespace PetoDex;

internal sealed class DuelMove
{
    public int Seq { get; init; }
    public int Seat { get; init; }
    public string Op { get; init; } = "";
    public int Hand { get; init; } = -1;
    public int Zone { get; init; } = -1;
    public bool Defense { get; init; }
    public bool Monster { get; init; }
    public string Choice { get; init; } = "";

    public static DuelMove Read(JsonElement item)
    {
        return new DuelMove
        {
            Seq = Number(item, "seq"),
            Seat = Number(item, "seat"),
            Op = Text(item, "op"),
            Hand = Number(item, "hand", -1),
            Zone = Number(item, "zone", -1),
            Defense = Flag(item, "defense"),
            Monster = Flag(item, "monster"),
            Choice = Text(item, "choice"),
        };
    }

    public bool Apply(DuelMatch match)
    {
        return Op switch
        {
            "summon" => match.NormalSummon(Hand, Defense),
            "set" => match.SetFromHand(Hand),
            "activateHand" => match.ActivateHand(Hand),
            "activateField" => match.ActivateField(Monster, Zone),
            "position" => match.ChangePosition(Zone),
            "battle" => match.EnterBattle(),
            "attack" => match.Attack(Zone),
            "fusion" => match.FusionSummon(),
            "end" => match.EndTurn(),
            "choose" => match.Choose(Choice),
            _ => false,
        };
    }

    private static int Number(JsonElement item, string field, int fallback = 0)
    {
        return item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : fallback;
    }

    private static string Text(JsonElement item, string field)
    {
        return item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static bool Flag(JsonElement item, string field)
    {
        return item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.True;
    }
}
