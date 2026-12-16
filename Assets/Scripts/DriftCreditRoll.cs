using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A clipped vertical roll. Sample the moving text at several nearby positions
// so only the digits blur, even on an overlay canvas without post-processing.
public sealed class DriftCreditRoll
{
    public const float Duration = 2.45f;
    public readonly TMP_Text Headline;
    public RectTransform Viewport { get; }
    public readonly TMP_Text Incoming;
    public string SecondsText => Incoming.text;
    readonly TMP_Text[] trails = new TMP_Text[5];
    public const float RollEnd = 1.14f;
    static readonly Color Gold = new Color32(255, 207, 100, 255);
    const float Travel = 70f;

    public DriftCreditRoll(Transform parent, Vector2 center)
    {
        Viewport = InstrumentCluster.Rect(parent, "Zone reward", center, new Vector2(395, Travel));
        Viewport.gameObject.AddComponent<RectMask2D>();
        Headline = InstrumentCluster.Label(Viewport, "", 43, Vector2.zero, Viewport.sizeDelta, Color.white);
        Headline.fontStyle = FontStyles.Bold | FontStyles.Italic;
        Incoming = Object.Instantiate(Headline, Viewport, false);
        Incoming.color = StageboundMenuUI.Mint;
        Incoming.fontSize = 49;
        for (int i = 0; i < trails.Length; i++)
        {
            trails[i] = Object.Instantiate(Headline, Viewport, false);
            trails[i].enabled = false;
        }
        Incoming.enabled = false;
    }

    public void ShowStart()
    {
        Incoming.color = Gold;
        Incoming.fontSize = 51;
        Headline.text = "DRIFT!";
        Headline.color = StageboundMenuUI.Mint;
        Headline.fontSize = 57;
        Render(0);
    }

    static float ScoreSize(float points) => points >= 1000000 ? 39 : 51;
    static string Points(float points) => $"{points:N0} <size=60%>PTS</size>";

    public void ShowScore(float points, float multiplier, float elapsed)
    {
        // Leave space for the multiplier and the thousands separator inside the mask.
        Incoming.fontSize = multiplier <= 1f ? ScoreSize(points)
            : points >= 1000000 ? 31 : points >= 100000 ? 38 : points >= 10000 ? 44 : 51;
        Incoming.text = Points(points) + (multiplier > 1f
            ? $"  <size=68%><color=#5BFFBF>×{multiplier:0.0}</color></size>" : "");
        if (Headline.enabled) Render(elapsed);
    }

    public void ShowReward(float points, float credit)
    {
        Headline.text = Points(points);
        Headline.color = Gold;
        Headline.fontSize = ScoreSize(points);
        Incoming.color = StageboundMenuUI.Mint;
        Incoming.fontSize = 49;
        Incoming.text = credit >= .0005f ? $"−{credit:0.000} s" : "0.000 s";
        Render(0);
    }

    public void Render(float elapsed)
    {
        float t = Mathf.InverseLerp(.78f, RollEnd, elapsed);
        float offset = Travel * Mathf.SmoothStep(0, 1, t);
        float blur = 4f * t * (1f - t);
        Headline.enabled = t < 1;
        Incoming.enabled = t > 0;
        Headline.rectTransform.anchoredPosition = Vector2.down * offset;
        Incoming.rectTransform.anchoredPosition = Vector2.up * (Travel - offset);
        Headline.alpha = Incoming.alpha = 1f - .62f * blur;

        for (int i = 0; i < trails.Length; i++)
        {
            var trail = trails[i];
            trail.enabled = blur > 0;
            if (!trail.enabled) continue;
            float sample = offset - (i + 1) * 2.7f * blur;
            var source = sample < Travel * .5f ? Headline : Incoming;
            trail.text = source.text;
            trail.fontSize = source.fontSize;
            var tint = source.color;
            tint.a = .14f * blur;
            trail.color = tint;
            trail.rectTransform.anchoredPosition = source.rectTransform.anchoredPosition
                + Vector2.up * ((i + 1) * 2.7f * blur);
        }
    }
}
