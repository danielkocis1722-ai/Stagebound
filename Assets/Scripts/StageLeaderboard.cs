using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class StageLeaderboard
{
    public const int Limit = 5;
    public const string Suffix = ".driftZones.top5.v1";

    [Serializable]
    public sealed class Entry
    {
        public string car;
        public float time, points;
    }

    public List<Entry> runs = new List<Entry>();

    public static StageLeaderboard Read(string route)
    {
        try
        {
            var board = JsonUtility.FromJson<StageLeaderboard>(PlayerPrefs.GetString(route + Suffix, "{}"));
            if (board?.runs != null)
            {
                board.runs.RemoveAll(e => e == null || !float.IsFinite(e.time) || e.time < 0 ||
                    !float.IsFinite(e.points) || e.points < 0 || string.IsNullOrEmpty(e.car));
                board.runs.Sort(Compare);
                if (board.runs.Count > Limit) board.runs.RemoveRange(Limit, board.runs.Count - Limit);
                return board;
            }
        }
        catch (ArgumentException) { }
        return new StageLeaderboard();
    }

    static int Compare(Entry a, Entry b)
    {
        int time = a.time.CompareTo(b.time);
        return time != 0 ? time : b.points.CompareTo(a.points);
    }

    // One entry per finish. Preserve earlier finishes on exact ties.
    public static int Submit(string route, string car, float time, float points)
    {
        if (!float.IsFinite(time) || time < 0 || !float.IsFinite(points) || points < 0) return 0;
        var board = Read(route);
        var entry = new Entry { car = string.IsNullOrWhiteSpace(car) ? "Unknown car" : car, time = time, points = points };
        int index = board.runs.FindIndex(other => Compare(entry, other) < 0);
        if (index < 0) index = board.runs.Count;
        if (index >= Limit) return 0;
        board.runs.Insert(index, entry);
        if (board.runs.Count > Limit) board.runs.RemoveAt(Limit);
        PlayerPrefs.SetString(route + Suffix, JsonUtility.ToJson(board));
        return index + 1;
    }
}
