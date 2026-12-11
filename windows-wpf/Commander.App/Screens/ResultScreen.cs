using System.Windows;
using System.Windows.Controls;
using Commander.Core;

namespace Commander.App.Screens;

/// 결과: 이겼는지, 왜 끝났는지, 라운드별 승패, 레이팅 변화
public sealed class ResultScreen : Screen
{
    public ResultScreen(AppModel model) : base(model) { }

    private static string Reason(string reason) => reason switch
    {
        "wins" => "먼저 5승",
        "rounds" => "정규 라운드 종료 (승수)",
        "deathmatch" => "데스매치에서 결판",
        "hp" => "상대의 체력을 모두 깎았어요",
        "surrender" => "항복",
        "forfeit" => "접속이 끊겨 기권패",
        _ => reason,
    };

    public override void Refresh()
    {
        Clear();
        var room = M.Room; var result = room?.Result;
        if (room is null) return;
        var seat = M.Seat;
        var won = result?.Winner is { } w && w == seat;
        var draw = result is not null && result.Winner is null;
        var title = result is null ? "결과를 불러오는 중…" : draw ? "무승부" : won ? "승리!" : "패배";
        Add(Ui.Txt(title, 72, draw || result is null ? Theme.Muted : won ? Theme.GoodBrush : Theme.TheirsBrush, FontWeights.Bold, TextAlignment.Center), 0, 70, W);
        if (result is not null) Add(Ui.Txt(Reason(result.Reason), 18, Theme.Muted, null, TextAlignment.Center), 0, 170, W);

        var chess = M.Chess;
        if (chess is not null)
        {
            var mine = seat < chess.RoundWins.Length ? chess.RoundWins[seat] : 0;
            var theirs = 1 - seat < chess.RoundWins.Length ? chess.RoundWins[1 - seat] : 0;
            Add(Ui.Txt($"라운드 승수  {mine} : {theirs}", 26, Theme.Text, FontWeights.Bold, TextAlignment.Center), 0, 220, W);

            var wrap = new WrapPanel { Width = 700, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var r in chess.RoundResults ?? Array.Empty<ChessRoundResult>())
            {
                var good = r.Winner == seat; var none = r.Winner is null;
                var label = Ui.Txt($"{(r.Deathmatch is not null ? "DM" : r.Round.ToString())}\n{(none ? "무" : good ? "승" : "패")}", 14, Theme.Text, FontWeights.Bold, TextAlignment.Center);
                var chip = new Border
                {
                    Child = label, Width = 56, Height = 52, Margin = new Thickness(5), CornerRadius = new CornerRadius(8),
                    Background = Theme.B(none ? Theme.C("#A0A0AD") : good ? Theme.Good : Theme.Theirs, 0.22),
                    BorderBrush = none ? Theme.Muted : good ? Theme.GoodBrush : Theme.TheirsBrush, BorderThickness = new Thickness(1.5),
                };
                wrap.Children.Add(chip);
            }
            Add(wrap, 290, 275);
        }

        if (result?.Ratings is { Length: > 0 } ratings && seat < ratings.Length && ratings[seat] is { } rc)
        {
            var sign = rc.Delta >= 0 ? "+" : "";
            Add(Ui.Txt($"레이팅 {rc.Before} → {rc.After}  ({sign}{rc.Delta})", 22, rc.Delta >= 0 ? Theme.GoodBrush : Theme.TheirsBrush, FontWeights.Bold, TextAlignment.Center), 0, 420, W);
        }
        else if (result is not null) Add(Ui.Txt("이 판은 전적이 남지 않아요 (연습·게스트·로그인 안 함)", 13, Theme.Muted, null, TextAlignment.Center), 0, 428, W);

        Add(Ui.Btn("로비로", () => M.LeaveRoom(), true, 20, 220, 56), 530, 520);
        Add(Ui.Txt("다시 하려면 로비로 나가서 새 판을 시작하세요.", 12, Theme.Muted, null, TextAlignment.Center), 0, 590, W);
    }
}
