namespace Commander.Core;

/// 재료 또는 무기 하나
public readonly record struct ChessItem(ChessItem.ItemKind Kind, string Id)
{
    public enum ItemKind { Material, Weapon }
}

/// 조합: 재료와 무기를 서로 합쳐 새 재료나 무기를 만든다. 규칙의 기준은 서버(server/src/chess/crafting.ts)이고,
/// 여기는 미리보기와 이름 표시를 위한 복사본이다. 무기 이름표: "a"(기본), "a*"(★2), "a+b"(융합, 사전순)
public static class Crafting
{
    public const double StarPower = 1.5;
    public const double HybridPower = 0.75;
    private static readonly string[] RarityOrder = { "common", "uncommon", "rare", "legendary" };

    public enum WeaponKind { Single, Star, Hybrid }

    public sealed record ParsedWeapon(WeaponKind Kind, string[] Parts, double Power);

    public static ParsedWeapon? ParseWeapon(string id, IReadOnlyList<ChessWeaponInfo> weapons)
    {
        bool Known(string n) => weapons.Any(w => w.Id == n);
        if (id.EndsWith('*'))
        {
            var b = id[..^1];
            return Known(b) ? new ParsedWeapon(WeaponKind.Star, new[] { b }, StarPower) : null;
        }
        if (id.Contains('+'))
        {
            var p = id.Split('+');
            if (p.Length != 2 || p[0].Length == 0 || p[1].Length == 0 || string.CompareOrdinal(p[0], p[1]) >= 0 || !Known(p[0]) || !Known(p[1])) return null;
            return new ParsedWeapon(WeaponKind.Hybrid, p, HybridPower);
        }
        return Known(id) ? new ParsedWeapon(WeaponKind.Single, new[] { id }, 1) : null;
    }

    /// 화면에 보여 줄 무기 정보. 기본 무기는 도감 그대로, ★2·융합은 이름과 설명을 만들어 낸다.
    public static ChessWeaponInfo? WeaponInfo(string id, IReadOnlyList<ChessWeaponInfo> weapons)
    {
        var parsed = ParseWeapon(id, weapons);
        if (parsed is null) return null;
        var parts = parsed.Parts.Select(p => weapons.First(w => w.Id == p)).ToArray();
        var first = parts[0];
        switch (parsed.Kind)
        {
            case WeaponKind.Single: return first;
            case WeaponKind.Star:
                return new ChessWeaponInfo(id, first.NameKo + " ★2", first.MaterialId, first.Rarity, first.Text + $" · 효과 {StarPower}배");
            default:
                var rarity = parts.Select(p => p.Rarity).MaxBy(r => Math.Max(0, Array.IndexOf(RarityOrder, r))) ?? first.Rarity;
                var pct = (int)Math.Round(HybridPower * 100);
                return new ChessWeaponInfo(id, parts[0].NameKo + " + " + parts[1].NameKo, "", rarity,
                    $"{parts[0].NameKo}: {parts[0].Text} / {parts[1].NameKo}: {parts[1].Text} (각각 {pct}%)");
        }
    }

    /// 두 아이템을 합친 결과. 합칠 수 없으면 null. (순서는 상관없다)
    public static ChessItem? Combine(ChessItem a, ChessItem b, IReadOnlyList<ChessWeaponInfo> weapons, IReadOnlyList<ChessFusion> fusions)
    {
        if (a.Kind == ChessItem.ItemKind.Material && b.Kind == ChessItem.ItemKind.Material)
        {
            if (a.Id == b.Id) return null;
            var pair = new[] { a.Id, b.Id }.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var f = fusions.FirstOrDefault(x => x.A == pair[0] && x.B == pair[1]);
            return f is null ? null : new ChessItem(ChessItem.ItemKind.Material, f.Result);
        }
        if (a.Kind == ChessItem.ItemKind.Weapon && b.Kind == ChessItem.ItemKind.Weapon)
        {
            var pa = ParseWeapon(a.Id, weapons); var pb = ParseWeapon(b.Id, weapons);
            if (pa?.Kind != WeaponKind.Single || pb?.Kind != WeaponKind.Single) return null;
            var id = a.Id == b.Id ? a.Id + "*" : string.Join("+", new[] { a.Id, b.Id }.OrderBy(x => x, StringComparer.Ordinal));
            return new ChessItem(ChessItem.ItemKind.Weapon, id);
        }
        var weapon = a.Kind == ChessItem.ItemKind.Weapon ? a : b;
        var material = a.Kind == ChessItem.ItemKind.Material ? a : b;
        var parsed = ParseWeapon(weapon.Id, weapons);
        if (parsed?.Kind != WeaponKind.Single || weapons.First(w => w.Id == weapon.Id).MaterialId != material.Id) return null;
        return new ChessItem(ChessItem.ItemKind.Weapon, weapon.Id + "*");
    }
}
