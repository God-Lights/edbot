using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Commander.Core;

namespace Commander.App.Screens;

/// 준비 단계: 상점에서 사고, 대기석에서 판으로 올리고, 재료·무기를 다룬다. 클릭으로 고르고 클릭으로 놓는다.
public sealed class PrepScreen : Screen
{
    private const double Cell = 76, BoardX = 176, BoardY = 82;
    private ChessItem? _selItem;

    public PrepScreen(AppModel model) : base(model) { }

    public override void Refresh()
    {
        Clear();
        var room = M.Room; var chess = M.Chess; var me = chess?.Me;
        if (room is null || chess is null || me is null)
        {
            Add(Ui.Txt("준비 화면을 불러오는 중…", 18, Theme.Muted, null, TextAlignment.Center), 0, 330, W);
            return;
        }
        var seat = M.Seat;
        AddHeader(room, chess, seat, () => Confirm("항복할까요?", "바로 패배해요.", "항복", M.Surrender));
        AddInfoStrip(room, chess, seat);
        AddTraits(me);
        AddBoard(room, chess, me);
        AddBench(me);
        AddShop(chess, me);
        AddSidePanel(chess, me);
        Tick();
    }

    private void Confirm(string title, string body, string yes, Action onYes)
    {
        var r = MessageBox.Show(body, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) onYes();
    }

    private void AddInfoStrip(RoomSnapshot room, ChessSnapshot chess, int seat)
    {
        string? text = null;
        Brush color = Theme.Muted;
        if (chess.Deathmatch is { } dm)
        {
            text = $"데스매치{(dm > 1 ? " " + dm : "")}! 이번 판을 이기면 우승 · 골드 +{chess.DeathmatchGold ?? 10}";
            color = Theme.WarnBrush;
        }
        else if (chess.LastRound is { } last)
        {
            var outcome = last.Winner is { } w ? (w == seat ? "승리" : "패배") : "무승부";
            var mine = seat < chess.RoundWins.Length ? chess.RoundWins[seat] : 0;
            var theirs = 1 - seat < chess.RoundWins.Length ? chess.RoundWins[1 - seat] : 0;
            text = chess.WinTarget is { } t
                ? $"지난 라운드 {last.Round}: {outcome} · 승수 {mine} : {theirs} ({t}승 먼저)"
                : $"지난 라운드 {last.Round}: {outcome}";
        }
        if (text is not null) Add(Ui.Txt(text, 13, color, FontWeights.SemiBold, TextAlignment.Center), 12, 684, 1256);
    }

    // ---- 왼쪽: 시너지 ----
    private void AddTraits(ChessSelfSnapshot me)
    {
        var col = new StackPanel { Width = 136 };
        col.Children.Add(Ui.Txt("시너지", 13, Theme.Muted, FontWeights.SemiBold));
        if (me.Synergies.Length == 0) col.Children.Add(Ui.Txt("같은 기물 2명 이상을 올리면 보너스", 11, Theme.Muted));
        foreach (var id in me.Synergies)
        {
            var info = M.Synergy(id);
            var t = Ui.Txt("◆ " + (info?.NameKo ?? id), 13, Theme.B("#E6C0F0"), FontWeights.SemiBold);
            t.Margin = new Thickness(0, 4, 0, 0);
            if (info is not null) t.ToolTip = info.Text;
            col.Children.Add(t);
        }
        Add(Ui.Panel(col, 8), 12, BoardY, 156, Cell * 4 + 0);
    }

    // ---- 판 ----
    private void AddBoard(RoomSnapshot room, ChessSnapshot chess, ChessSelfSnapshot me)
    {
        var canvas = new Canvas { Width = Cell * 8, Height = Cell * 4 };
        var byCell = me.Board.Where(u => u.Col is not null && u.Row is not null).ToDictionary(u => u.Row!.Value * 8 + u.Col!.Value);
        for (var row = 0; row < 4; row++)
            for (var col = 0; col < 8; col++)
            {
                var r = row; var c = col;
                var dark = (row + col) % 2 == 1;
                var cell = new Border { Width = Cell, Height = Cell, Background = dark ? Theme.BoardDark : Theme.BoardLight, Cursor = Cursors.Hand };
                cell.MouseLeftButtonUp += (_, _) => OnBoardCell(c, r, byCell.GetValueOrDefault(r * 8 + c), me);
                canvas.Children.Add(cell.At(col * Cell, row * Cell));
                if (byCell.TryGetValue(row * 8 + col, out var unit))
                {
                    var tok = Ui.Token(M.Display(unit.DefId, unit.Star, unit.Weapon is not null), Cell - 6, M.SelUid == unit.Uid, Theme.Mine);
                    tok.IsHitTestVisible = false;
                    canvas.Children.Add(tok.At(col * Cell + 3, row * Cell + 3));
                }
            }
        var frame = new Border { Child = canvas, BorderBrush = Theme.GoldBrush, BorderThickness = new Thickness(2) };
        Add(frame, BoardX - 2, BoardY - 2);
        var cap = Ui.Txt($"판 {me.Board.Length} / {chess.DeployCap}", 12, me.Board.Length > chess.DeployCap ? Theme.TheirsBrush : Theme.Muted, FontWeights.SemiBold);
        Add(cap, BoardX, BoardY + Cell * 4 + 4);
        if (room.Mobius == true) Add(new Rectangle { Width = 36, Height = Cell * 4, Fill = new LinearGradientBrush(Color.FromArgb(120, 176, 64, 190), Colors.Transparent, 0), IsHitTestVisible = false }, BoardX, BoardY);
    }

    private void OnBoardCell(int col, int row, ChessUnitView? occupant, ChessSelfSnapshot me)
    {
        if (me.Done) return;
        if (M.SelWeapon is { } weapon)
        {
            if (occupant is not null) M.Equip(weapon, occupant.Uid);
            return;
        }
        if (M.SelUid is { } uid)
        {
            if (occupant?.Uid == uid) { M.SelUid = null; M.Notify(); return; }
            M.Deploy(uid, col, row);
            return;
        }
        if (occupant is not null) { M.SelUid = occupant.Uid; M.Notify(); }
    }

    // ---- 대기석 ----
    private void AddBench(ChessSelfSnapshot me)
    {
        var y = BoardY + Cell * 4 + 24;
        Add(Ui.Txt("대기석", 12, Theme.Muted, FontWeights.SemiBold), 12, y + 28);
        var n = me.Bench.Length;
        var size = Math.Min(Cell, (Cell * 8) / Math.Max(1, n));
        for (var i = 0; i < n; i++)
        {
            var unit = me.Bench[i];
            var slot = new Border { Width = size - 4, Height = size - 4, Background = Theme.B("#141B38"), CornerRadius = new CornerRadius(8), BorderBrush = Theme.B(Theme.Gold, 0.25), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            var idx = i;
            slot.MouseLeftButtonUp += (_, _) => OnBenchSlot(unit, me);
            Add(slot, BoardX + i * size, y);
            if (unit is not null)
            {
                var tok = Ui.Token(M.Display(unit.DefId, unit.Star, unit.Weapon is not null), size - 10, M.SelUid == unit.Uid, Theme.Mine);
                tok.IsHitTestVisible = false;
                Add(tok, BoardX + i * size + 3, y + 3);
            }
        }
    }

    private void OnBenchSlot(ChessUnitView? unit, ChessSelfSnapshot me)
    {
        if (me.Done) return;
        if (M.SelWeapon is { } weapon) { if (unit is not null) M.Equip(weapon, unit.Uid); return; }
        if (M.SelUid is { } uid)
        {
            if (unit?.Uid == uid) { M.SelUid = null; M.Notify(); return; }
            // 판 위의 기물이면 대기석으로 내린다
            if (me.Board.Any(b => b.Uid == uid)) { M.Bench(uid); return; }
            if (unit is not null) { M.SelUid = unit.Uid; M.Notify(); }
            return;
        }
        if (unit is not null) { M.SelUid = unit.Uid; M.Notify(); }
    }

    // ---- 상점 ----
    private void AddShop(ChessSnapshot chess, ChessSelfSnapshot me)
    {
        const double y = 494, h = 138;
        var canReroll = me.Gold >= me.RerollCost && !me.Done;
        var gold = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        gold.Children.Add(Ui.Txt($"● {me.Gold}", 24, Theme.B("#F7C74D"), FontWeights.Bold, TextAlignment.Center));
        gold.Children.Add(Ui.Txt($"다음 +{me.NextIncome}", 12, Theme.Muted, null, TextAlignment.Center));
        Add(Ui.Panel(gold, 6, 10, Theme.B("#10152E"), Theme.B("#F7C74D", 0.6)), 12, y, 108, 66);
        var reroll = Ui.Btn($"새로고침  ●{me.RerollCost}", M.Reroll, false, 13, 108, 64);
        reroll.IsEnabled = canReroll;
        Add(reroll, 12, y + 74);

        var odds = chess.ShopOdds.Length >= 4 ? $"확률 {string.Join(" / ", chess.ShopOdds.Select(o => o + "%"))}" : "";
        Add(Ui.Txt(odds, 11, Theme.Muted), 130, y - 18);
        for (var slot = 0; slot < me.Shop.Length; slot++)
        {
            var id = me.Shop[slot];
            var s = slot;
            var card = new Border
            {
                Width = 124, Height = h, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2),
                Cursor = id is null ? Cursors.Arrow : Cursors.Hand,
            };
            if (id is null)
            {
                card.Background = Theme.B("#0B0F22"); card.BorderBrush = Theme.B(Theme.Gold, 0.15);
                card.Child = Ui.Txt("구매 완료", 12, Theme.Muted, null, TextAlignment.Center);
            }
            else
            {
                var info = M.Unit(id);
                var cost = Theme.CostColor(info?.Cost ?? 1);
                card.BorderBrush = Theme.B(cost);
                card.Background = new LinearGradientBrush(Color.FromArgb(110, cost.R, cost.G, cost.B), Color.FromArgb(30, cost.R, cost.G, cost.B), 90);
                var st = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var icon = Ui.PieceIcon(info?.Piece, 58, Theme.PieceColor(info?.Piece)); icon.HorizontalAlignment = HorizontalAlignment.Center;
                st.Children.Add(icon);
                st.Children.Add(Ui.Txt(info?.NameKo ?? id, 14, Theme.Text, FontWeights.Bold, TextAlignment.Center));
                st.Children.Add(Ui.Txt($"{Theme.PieceName(info?.Piece)} · {info?.Faction}", 11, Theme.Muted, null, TextAlignment.Center));
                st.Children.Add(Ui.Txt($"● {info?.Cost ?? 1}", 14, Theme.B("#F7C74D"), FontWeights.Bold, TextAlignment.Center));
                card.Child = st;
                card.ToolTip = info is null ? null : $"{info.NameKo} (체력 {info.Hp}, 공격 {info.Atk})\n{info.AbilityText}";
                card.MouseLeftButtonUp += (_, _) => { if (!me.Done) M.Buy(s); };
            }
            Add(card, 130 + slot * 130, y);
        }
    }

    // ---- 오른쪽 패널 ----
    private void AddSidePanel(ChessSnapshot chess, ChessSelfSnapshot me)
    {
        const double x = 800, w = 468;
        // 선택한 기물/무기 정보
        var info = SelectedInfo(chess, me);
        Add(info, x, 82, w, 150);
        // 자원
        Add(ResourcePanel(chess, me), x, 242, w, 330);
        // 상대 상태 + 준비 끝
        if (chess.Opponent is { } opp)
            Add(Ui.Txt($"상대 {opp.BoardCount}기 배치 · {(opp.Done ? "준비 끝" : "준비 중")}", 13, opp.Done ? Theme.GoodBrush : Theme.Muted, FontWeights.SemiBold, TextAlignment.Center), x, 582, w);
        var autoBtn = Ui.Btn("자동 배치", () => M.AutoPlace(), false, 14, 0, 40);
        autoBtn.IsEnabled = !me.Done;
        Add(autoBtn, x, 612, 140);
        var done = Ui.Btn(me.Done ? "준비 완료 · 기다리는 중" : "준비 끝", () =>
        {
            if (me.Board.Length == 0) Confirm("판에 기물이 없어요", "기물 없이 싸우면 이 라운드는 져요. 그래도 준비 끝?", "그래도 준비 끝", M.Done);
            else M.Done();
        }, true, 18, 0, 56);
        done.IsEnabled = !me.Done;
        Add(done, x + 150, 606, w - 150);
    }

    private FrameworkElement SelectedInfo(ChessSnapshot chess, ChessSelfSnapshot me)
    {
        var st = new StackPanel();
        if (M.SelWeapon is { } wid)
        {
            var w = M.Weapon(wid);
            st.Children.Add(Ui.Txt("무기: " + (w?.NameKo ?? wid), 16, Theme.Text, FontWeights.Bold));
            st.Children.Add(Ui.Txt(w?.Text ?? "", 12, Theme.WarnBrush));
            st.Children.Add(Ui.Txt("낄 기물을 누르세요", 12, Theme.Muted));
            st.Children.Add(Ui.Btn("취소", () => { M.SelWeapon = null; M.Notify(); }, false, 12, 0, 28));
        }
        else if (M.SelUid is { } uid && FindUnit(me, uid) is { } unit)
        {
            var u = M.Unit(unit.DefId);
            var onBoard = me.Board.Any(b => b.Uid == uid);
            st.Children.Add(Ui.HStack(10, Ui.Txt($"{u?.NameKo ?? unit.DefId}  {(unit.Star >= 2 ? "★★" : "★")}", 18, Theme.Text, FontWeights.Bold),
                Ui.Txt($"{Theme.PieceName(u?.Piece)} · {u?.Faction} · {u?.Role} · ● {u?.Cost}", 12, Theme.Muted)));
            st.Children.Add(Ui.Txt($"체력 {u?.Hp}  공격 {u?.Atk}" + (unit.Weapon is not null ? $"  무기 {M.Weapon(unit.Weapon)?.NameKo}" : ""), 13, Theme.Text));
            st.Children.Add(Ui.Txt(u?.AbilityText ?? "", 12, Theme.Muted));
            if (unit.Evo is { } evo) st.Children.Add(Ui.Txt($"진화 진행: 엔진 {evo.Engine:0}% · 코어 {evo.Core:0}%", 12, Theme.GoodBrush));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var sellText = $"판매 +{Sell(u?.Cost ?? 1, unit.Star)}";
            var sell = Ui.Btn(sellText, () => M.Sell(uid), false, 13, 0, 30); sell.IsEnabled = !me.Done; row.Children.Add(sell);
            if (onBoard) { var bench = Ui.Btn("대기석으로", () => M.Bench(uid), false, 13, 0, 30); bench.Margin = new Thickness(8, 0, 0, 0); bench.IsEnabled = !me.Done; row.Children.Add(bench); }
            if (unit.Weapon is not null) { var off = Ui.Btn("무기 빼기", () => M.Unequip(uid), false, 13, 0, 30); off.Margin = new Thickness(8, 0, 0, 0); off.IsEnabled = !me.Done; row.Children.Add(off); }
            var close = Ui.Btn("닫기", () => { M.SelUid = null; M.Notify(); }, false, 13, 0, 30); close.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(close);
            st.Children.Add(row);
        }
        else
        {
            st.Children.Add(Ui.Txt("기물을 눌러 고르고, 판의 칸을 눌러 놓아요.", 14, Theme.Text, FontWeights.SemiBold));
            st.Children.Add(Ui.Txt("상점 카드를 누르면 사요. 같은 캐릭터 3장 = ★★. 골드 10마다 이자 +1 (최대 +3).", 12, Theme.Muted));
            st.Children.Add(Ui.Txt("판에 올릴 수 있는 수는 라운드마다 늘어요.", 12, Theme.Muted));
        }
        return Ui.Panel(st, 12);
    }

    private static ChessUnitView? FindUnit(ChessSelfSnapshot me, string uid) =>
        me.Board.FirstOrDefault(u => u.Uid == uid) ?? me.Bench.FirstOrDefault(u => u?.Uid == uid);

    private static int Sell(int cost, int star) => cost * (star >= 2 ? 3 : 1);

    // ---- 자원: 광물 시장, 재련대, 재료·무기 ----
    private FrameworkElement ResourcePanel(ChessSnapshot chess, ChessSelfSnapshot me)
    {
        var st = new StackPanel();
        if (chess.Market.Length == 0 && me.Materials.Count == 0 && me.Weapons.Count == 0)
        {
            st.Children.Add(Ui.Txt("자원", 13, Theme.Muted, FontWeights.SemiBold));
            st.Children.Add(Ui.Txt("이 판에는 자원 시스템이 없어요.", 12, Theme.Muted));
            return Ui.Panel(st, 12);
        }
        st.Children.Add(Ui.Txt("광물 시장 (라운드에 한 개)", 13, Theme.Muted, FontWeights.SemiBold));
        var market = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
        for (var i = 0; i < chess.Market.Length; i++)
        {
            var m = chess.Market[i]; var slot = i;
            var b = Ui.Btn($"{M.Material(m.Material)?.NameKo ?? m.Material}  ●{m.Price}", () => M.Market(slot), false, 12, 0, 28);
            b.Margin = new Thickness(0, 0, 6, 4); b.IsEnabled = !me.MarketBought && !me.Done && me.Gold >= m.Price;
            market.Children.Add(b);
        }
        if (chess.Market.Length == 0) market.Children.Add(Ui.Txt("없음", 12, Theme.Muted));
        st.Children.Add(market);

        var smelt = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        smelt.Children.Add(Ui.Txt("재련대", 13, Theme.Muted, FontWeights.SemiBold));
        foreach (var s in me.Smelters)
        {
            var t = Ui.Txt(s is null ? "비어 있음" : M.Weapon(s)?.NameKo ?? M.Material(s)?.NameKo ?? s, 12, s is null ? Theme.Muted : Theme.WarnBrush);
            smelt.Children.Add(Ui.Panel(t, 4, 6, Theme.B("#10152E")).WithMargin(8, 0, 0, 0));
        }
        st.Children.Add(smelt);

        st.Children.Add(Ui.Txt("내 재료·무기 (눌러서 고르고, 다른 것을 눌러 합쳐요)", 13, Theme.Muted, FontWeights.SemiBold));
        var items = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
        foreach (var kv in me.Materials.Where(k => k.Value > 0).OrderBy(k => k.Key, StringComparer.Ordinal))
            items.Children.Add(ItemChip(new ChessItem(ChessItem.ItemKind.Material, kv.Key), kv.Value, me));
        foreach (var kv in me.Weapons.Where(k => k.Value > 0).OrderBy(k => k.Key, StringComparer.Ordinal))
            items.Children.Add(ItemChip(new ChessItem(ChessItem.ItemKind.Weapon, kv.Key), kv.Value, me));
        if (items.Children.Count == 0) items.Children.Add(Ui.Txt("없음", 12, Theme.Muted));
        st.Children.Add(items);

        if (_selItem is { } sel && !HasItem(me, sel)) _selItem = null;
        if (_selItem is { } picked)
        {
            var box = new StackPanel();
            var name = M.ItemName(picked);
            var text = picked.Kind == ChessItem.ItemKind.Weapon ? M.Weapon(picked.Id)?.Text : null;
            box.Children.Add(Ui.Txt($"고른 것: {name}" + (text is null ? "" : " — " + text), 12, Theme.Text));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            if (picked.Kind == ChessItem.ItemKind.Material)
            {
                var b = Ui.Btn("재련하기", () => { M.Smelt(picked.Id); _selItem = null; }, false, 12, 0, 28);
                b.IsEnabled = !me.Done && me.Smelters.Any(s => s is null);
                row.Children.Add(b);
            }
            else
            {
                var b = Ui.Btn("기물에 끼우기", () => { M.SelWeapon = picked.Id; M.SelUid = null; _selItem = null; M.Notify(); }, false, 12, 0, 28);
                b.IsEnabled = !me.Done;
                row.Children.Add(b);
            }
            var cancel = Ui.Btn("선택 해제", () => { _selItem = null; M.Notify(); }, false, 12, 0, 28); cancel.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(cancel);
            box.Children.Add(row);
            st.Children.Add(box);
        }
        return Ui.Panel(st, 12);
    }

    private static bool HasItem(ChessSelfSnapshot me, ChessItem i) =>
        (i.Kind == ChessItem.ItemKind.Material ? me.Materials : me.Weapons).GetValueOrDefault(i.Id) > 0;

    private FrameworkElement ItemChip(ChessItem item, int count, ChessSelfSnapshot me)
    {
        var color = item.Kind == ChessItem.ItemKind.Material
            ? Theme.RarityColor(M.Material(item.Id)?.Rarity)
            : Theme.RarityColor(M.Weapon(item.Id)?.Rarity);
        var selected = _selItem == item;
        var label = Ui.Txt($"{(item.Kind == ChessItem.ItemKind.Weapon ? "⚔ " : "◆ ")}{M.ItemName(item)}{(count > 1 ? " ×" + count : "")}", 12, Theme.Text, FontWeights.SemiBold);
        label.TextWrapping = TextWrapping.NoWrap;
        var chip = new Border
        {
            Child = label, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
            Background = Theme.B(color, selected ? 0.4 : 0.16), BorderBrush = selected ? Brushes.White : Theme.B(color, 0.8), BorderThickness = new Thickness(selected ? 2 : 1),
        };
        chip.MouseLeftButtonUp += (_, _) =>
        {
            if (me.Done) return;
            if (_selItem is { } first && first != item && M.Catalog is { } cat)
            {
                var result = Crafting.Combine(first, item, cat.Weapons, cat.Fusions ?? Array.Empty<ChessFusion>());
                if (result is null) { M.Toast("그 둘은 합칠 수 없어요."); _selItem = item; M.Notify(); return; }
                _selItem = null; M.Combine(first, item); return;
            }
            _selItem = selected ? null : item;
            M.Notify();
        };
        if (item.Kind == ChessItem.ItemKind.Weapon && M.Weapon(item.Id) is { } wi) chip.ToolTip = wi.Text;
        return chip;
    }
}

internal static class UiExt
{
    public static T WithMargin<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
}
