using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A clipped vertical roll. Sample the moving text at several nearby positions
// so only the digits blur, even on an overlay canvas without post-processing.
public sealed class DriftCreditRoll
{
    public const float Duration = 2.45f;
    public readonly TMP_Text Headline;
    readonly TMP_Text seconds;
    readonly TMP_Text[] trails = new TMP_Text[5];
    const float Travel = 70f;

    public DriftCreditRoll(Transform parent, Vector2 center)
    {
        var viewport = InstrumentCluster.Rect(parent, "Zone reward", center, new Vector2(395, Travel));
        viewport.gameObject.AddComponent<RectMask2D>();
        Headline = InstrumentCluster.Label(viewport, "", 43, Vector2.zero, viewport.sizeDelta, Color.white);
        Headline.fontStyle = FontStyles.Bold | FontStyles.Italic;
        seconds = Object.Instantiate(Headline, viewport, false);
        seconds.color = StageboundMenuUI.Mint;
        seconds.fontSize = 49;
        for (int i = 0; i < trails.Length; i++)
        {
            trails[i] = Object.Instantiate(Headline, viewport, false);
            trails[i].enabled = false;
        }
        seconds.enabled = false;
    }

    public void ShowStart()
    {
        Headline.text = "DRIFT!";
        Headline.color = StageboundMenuUI.Mint;
        Headline.fontSize = 57;
        Render(0);
    }

    public void ShowReward(float points, float credit)
    {
        Headline.text = $"+{points:N0} PTS";
        Headline.color = new Color32(255, 207, 100, 255);
        Headline.fontSize = 43;
        seconds.text = credit >= .0005f ? $"−{credit:0.000} s" : "0.000 s";
        Render(0);
    }

    public void Render(float elapsed)
    {
        float t = Mathf.InverseLerp(.78f, 1.14f, elapsed);
        float offset = Travel * Mathf.SmoothStep(0, 1, t);
        float blur = 4f * t * (1f - t);
        Headline.enabled = t < 1;
        seconds.enabled = t > 0;
        Headline.rectTransform.anchoredPosition = Vector2.down * offset;
        seconds.rectTransform.anchoredPosition = Vector2.up * (Travel - offset);
        Headline.alpha = seconds.alpha = 1f - .62f * blur;

        for (int i = 0; i < trails.Length; i++)
        {
            var trail = trails[i];
            trail.enabled = blur > 0;
            if (!trail.enabled) continue;
            float sample = offset - (i + 1) * 2.7f * blur;
            var source = sample < Travel * .5f ? Headline : seconds;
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
