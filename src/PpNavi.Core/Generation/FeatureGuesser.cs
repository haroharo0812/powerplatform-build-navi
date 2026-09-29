using PpNavi.Core.Models;

namespace PpNavi.Core.Generation;

/// <summary>
/// 公開事例の題名・説明・見出しから、使われている機能群を推定する（マスタの keywords を使う）。
/// あくまで候補の初期値で、追加するときに利用者が直せる。
/// </summary>
public static class FeatureGuesser
{
    public static List<string> Guess(MasterData master, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var result = new List<string>();
        foreach (var feature in master.Features.Where(f => f.Selectable && f.Keywords.Count > 0))
        {
            if (feature.Keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(feature.Code);
            }
        }

        // 「Power Apps」だけで当たったキャンバス アプリは、モデル駆動型と明記されていれば外す
        if (result.Contains("MODEL_APP") && result.Contains("CANVAS_APP")
            && !text.Contains("キャンバス", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("canvas", StringComparison.OrdinalIgnoreCase))
        {
            result.Remove("CANVAS_APP");
        }

        return result;
    }

    /// <summary>
    /// 選んだ機能群から、希望の初期値を推定する（既定値と違うものだけ返す）。
    /// Dataverse → 保存先 Dataverse、SharePoint リスト → 保存先 SharePoint、Power Pages → 社外利用、
    /// Copilot Studio / AI Builder → AI 活用、Premium の機能群 → Premium ライセンス。
    /// </summary>
    public static Dictionary<string, string> GuessPresets(MasterData master, IReadOnlyCollection<string> features)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Set(string question, string choice)
        {
            if (master.FindQuestion(question)?.Find(choice) is not null)
            {
                map[question] = choice;
            }
        }

        bool Has(string code) => features.Contains(code, StringComparer.OrdinalIgnoreCase);

        // Dataverse 上で動くもの（Business Central は別データベースなので含めない）
        if (Has("DATAVERSE") || Has("MODEL_APP") || Has("POWER_PAGES") || Has("D365_SALES") || Has("D365_CS") || Has("D365_FS"))
        {
            Set("storage", "dataverse");
        }
        else if (Has("SP_LISTS"))
        {
            Set("storage", "sharepoint");
        }

        if (Has("POWER_PAGES"))
        {
            Set("users", "external");
        }

        if (Has("COPILOT_STUDIO") || Has("AI_BUILDER"))
        {
            Set("ai", "yes");
        }

        if (features.Any(f => master.FindFeature(f)?.IsPremium == true))
        {
            Set("license", "premium");
        }

        // 既定値と同じものは初期値として持たない
        foreach (var (question, choice) in map.ToList())
        {
            if (string.Equals(master.FindQuestion(question)?.DefaultChoice?.Code, choice, StringComparison.OrdinalIgnoreCase))
            {
                map.Remove(question);
            }
        }

        return map;
    }
}
