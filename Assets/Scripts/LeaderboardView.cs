using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class LeaderboardView
{
    readonly TMP_Text[] cars, times, points;
    readonly Image[] rows;
    readonly TMP_Text heading;
    static readonly Color Mint = StageboundMenuUI.Mint;
    static readonly Color Muted = StageboundMenuUI.Muted;

    public LeaderboardView(Transform parent, float x, float y, bool compact)
    {
        int count = compact ? 3 : StageLeaderboard.Limit;
        float width = compact ? 548 : 640;
        float height = compact ? 30 : 57;
        float top = compact ? 34 : 80;
        var panel = StageboundMenuUI.Panel(parent, "Local leaderboard", Vector2.up, new Vector2(x, -y),
            new Vector2(width, top + count * height), new Color32(9, 16, 25, 255));
        StageboundMenuUI.Panel(panel, "Accent", Vector2.up, Vector2.zero, new Vector2(width, 3), Mint);
        TMP_Text Cell(string text, float left, float pos, float w, float h, float size, Color color, bool right = false)
        {
            var label = StageboundMenuUI.Text(panel, text, size, new Vector2(left, -pos), new Vector2(w, h), color);
            label.alignment = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            return label;
        }
        heading = Cell("", 16, 3, width - 32, compact ? 31 : 48, compact ? 15 : 22, Mint);
        if (!compact) Cell("RANK     CAR", 16, 46, 270, 30, 14, Muted);
        float header = compact ? 4 : 46;
        Cell("DRIFT PTS", width - 295, header, 108, 30, 14, Muted, true);
        Cell("FINAL TIME", width - 165, header, 145, 30, 14, Muted, true);
        rows = new Image[count]; cars = new TMP_Text[count]; times = new TMP_Text[count]; points = new TMP_Text[count];
        for (int i = 0; i < count; i++)
        {
            float pos = top + i * height;
            rows[i] = StageboundMenuUI.Panel(panel, "Place " + (i + 1), Vector2.up,
                new Vector2(0, -pos), new Vector2(width, height - 2), Color.clear).GetComponent<Image>();
            Cell((i + 1).ToString("00"), 16, pos, 40, height, compact ? 16 : 21, i == 0 ? new Color32(255, 207, 100, 255) : Muted);
            float indent = compact ? 56 : 82;
            cars[i] = Cell("", indent, pos, width - 300 - indent, height, compact ? 16 : 22, Color.white);
            points[i] = Cell("", width - 295, pos, 108, height, compact ? 16 : 20, Muted, true);
            times[i] = Cell("", width - 165, pos, 145, height, compact ? 17 : 23, Color.white, true);
        }
    }

    public void Show(StageLeaderboard board, int rank = 0)
    {
        heading.text = rows.Length == 3 ? "LOCAL TOP 3" : "LOCAL LEADERBOARD   /   TOP 5";
        for (int i = 0; i < rows.Length; i++)
        {
            var entry = i < board.runs.Count ? board.runs[i] : null;
            bool current = i + 1 == rank;
            rows[i].color = current ? new Color32(21, 65, 60, 255) :
                i % 2 == 0 ? new Color32(16, 30, 43, 255) : new Color32(12, 23, 35, 255);
            cars[i].text = entry?.car ?? (i == 0 ? "No finishes yet" : "--");
            points[i].text = entry == null ? "--" : entry.points.ToString("N0");
            times[i].text = entry == null ? "--:--.---" : RaceTimer.FormatTime(entry.time);
            times[i].color = current ? Mint : entry == null ? Muted : Color.white;
        }
    }
}
