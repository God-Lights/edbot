using System.Windows;
using System.Windows.Controls;
using Commander.Core;

namespace Commander.App.Screens;

/// 방 로비: 두 사람이 모여 준비를 누르면 시작한다
public sealed class RoomScreen : Screen
{
    private readonly bool _auto;
    private bool _autoSent;

    public RoomScreen(AppModel model) : base(model)
    {
        _auto = model.Room?.Code is "ADMN" or "ADMF" or "ADMX";
    }

    public override void Refresh()
    {
        Clear();
        var room = M.Room;
        if (room is null) return;
        Add(Ui.Txt("방 코드", 16, Theme.Muted, null, TextAlignment.Center), 0, 70, W);
        Add(Ui.Txt(room.Code, 72, Theme.GoldBrush, FontWeights.Bold, TextAlignment.Center), 0, 96, W);
        var bot = room.Code is "ADMN" or "ADMF" or "ADMX";
        Add(Ui.Txt(bot ? "봇과 한 판이에요. 준비를 누르면 시작해요." : "친구에게 이 코드를 알려 주세요.", 15, Theme.Muted, null, TextAlignment.Center), 0, 196, W);
        if (room.Mobius == true) Add(Ui.Txt("무한 모드 (앞면·밑면, 이음매, 웜홀)", 14, Theme.AccentBrush, FontWeights.Bold, TextAlignment.Center), 0, 222, W);

        var list = new StackPanel { Width = 520 };
        for (var seat = 0; seat < 2; seat++)
        {
            var p = room.Players.FirstOrDefault(x => x.Seat == seat);
            var row = new Grid { Height = 56, Margin = new Thickness(0, 0, 0, 10) };
            var color = seat == M.Seat ? Theme.Mine : Theme.Theirs;
            var name = Ui.Txt(p is null ? "기다리는 중…" : p.Name + (p.Id == M.MyId ? " (나)" : ""), 19, p is null ? Theme.Muted : Theme.Text, FontWeights.Bold);
            name.Margin = new Thickness(16, 0, 0, 0);
            var state = Ui.Txt(p is null ? "" : p.Ready ? "준비 완료" : p.Connected ? "준비 중" : "연결 끊김", 15, p?.Ready == true ? Theme.GoodBrush : Theme.Muted, FontWeights.Bold);
            state.HorizontalAlignment = HorizontalAlignment.Right; state.Margin = new Thickness(0, 0, 16, 0);
            row.Children.Add(new System.Windows.Controls.Border { CornerRadius = new CornerRadius(10), Background = Theme.B(color, 0.16), BorderBrush = Theme.B(color, 0.6), BorderThickness = new Thickness(1.5) });
            row.Children.Add(name); row.Children.Add(state);
            list.Children.Add(row);
        }
        Add(list, 380, 290);

        var me = M.Me;
        var ready = me?.Ready == true;
        Add(Ui.Btn(ready ? "준비 취소" : "준비", () => M.Ready(!ready), !ready, 20, 220, 56), 380, 470);
        Add(Ui.Btn("나가기", () => M.LeaveRoom(), false, 16, 120, 56), 616, 470);
        Add(Ui.Btn("코드 복사", () => { try { Clipboard.SetText(room.Code); M.Toast("방 코드를 복사했어요"); } catch { } }, false, 14, 120, 56), 750, 470);

        // 봇 방에서는 들어오면 바로 준비한다
        if (_auto && !_autoSent && me is not null && !me.Ready) { _autoSent = true; M.Ready(true); }
    }
}
