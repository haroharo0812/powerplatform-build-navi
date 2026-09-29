using PpNavi.Core.Models;
using PpNavi.Core.Spec;

namespace PpNavi.Core.Generation;

/// <summary>
/// 選択内容（機能群 or シナリオ + 希望）と、内部に構築した最新仕様から構築手順書を組み立てる。
/// <para>章立て: 事前準備 → 機能群ごとの構築・設定 → テストと展開 → 運用と保守。</para>
/// <para>各手順は公式ドキュメントの最新の目次と照合し、更新日と公式手順の抜粋を添える。</para>
/// DB や画面には触らない純粋な処理なので、単体テストで網羅できる。
/// </summary>
public sealed class GuideBuilder(MasterData master)
{
    public const int ExcerptLimit = 8;
    public const int ReleaseTopicsPerProduct = 10;
    public const int ModulesPerProduct = 3;
    public const int StaleSpecDays = 30;

    public GuideDocument Build(GuideSelection selection, ISpecSnapshot snapshot, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(snapshot);

        var scenario = ResolveScenario(selection);
        var (choices, fromScenario) = ResolveChoices(selection, scenario);
        var features = ResolveFeatures(selection, scenario, choices);
        var featureSet = features.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var guide = new GuideDocument
        {
            Mode = scenario is null ? GuideSelection.FeatureMode : GuideSelection.ScenarioMode,
            ScenarioCode = scenario?.Code,
            ScenarioName = scenario?.Name,
            ScenarioSummary = scenario?.Summary,
            ScenarioEffect = scenario?.Effect,
            ScenarioIsCustom = scenario?.IsCustom ?? false,
            ScenarioSourceUrl = scenario?.SourceUrl,
            ScenarioSourceTitle = scenario?.SourceTitle,
            ScenarioSourceName = scenario?.SourceName,
            ScenarioSourceDate = scenario?.SourceDate,
            CreatedAt = now,
            SpecRunId = snapshot.LatestRun?.RunId,
            SpecAsOf = snapshot.LatestRun?.FinishedAt ?? snapshot.LatestRun?.StartedAt,
        };

        foreach (var (code, reason) in features)
        {
            var feature = master.FindFeature(code)!;
            guide.Features.Add(new GuideFeature
            {
                Code = feature.Code,
                Brand = feature.Brand,
                Name = DisplayName(feature),
                Reason = reason,
                IsPremium = feature.IsPremium,
                LicenseNote = feature.LicenseNote,
            });
        }

        foreach (var question in master.Questions)
        {
            if (choices.TryGetValue(question.Code, out var answer) && question.Find(answer) is { } choice)
            {
                guide.Choices.Add(new GuideChoice
                {
                    Question = question.Text,
                    Answer = choice.Text + (choice.IsPremium ? "［Premium］" : ""),
                    FromScenario = fromScenario.Contains(question.Code),
                });
            }
        }

        var templates = SelectSteps(scenario, choices, featureSet);
        var docs = snapshot.GetDocs(templates.Select(t => t.DocRef)
            .Concat(features.Keys.Select(k => master.FindFeature(k)?.WhatsNewDoc))
            .Where(d => d is not null && !LearnUrls.IsExternal(d))
            .Select(d => d!));

        BuildChapters(guide, templates, features.Keys.ToList(), snapshot, docs);
        AddNotices(guide, choices, featureSet, snapshot, now);
        AddReleaseTopics(guide, features.Keys, snapshot, now, docs);
        AddLearning(guide, features.Keys, snapshot);

        guide.Title = string.IsNullOrWhiteSpace(selection.Title) ? MakeTitle(guide, scenario) : selection.Title.Trim();
        return guide;
    }

    // ------------------------------------------------------------------
    // 選択内容の解決
    // ------------------------------------------------------------------

    private ScenarioDef? ResolveScenario(GuideSelection selection)
    {
        if (selection.Mode != GuideSelection.ScenarioMode)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(selection.ScenarioCode))
        {
            throw new InvalidOperationException("シナリオを選んでください。");
        }

        return master.FindScenario(selection.ScenarioCode)
               ?? throw new InvalidOperationException($"シナリオ「{selection.ScenarioCode}」がマスタにありません。");
    }

    /// <summary>既定値 → シナリオの初期値 → 画面で選んだ値 の順に上書きする。</summary>
    internal (Dictionary<string, string> Choices, HashSet<string> FromScenario) ResolveChoices(GuideSelection selection, ScenarioDef? scenario)
    {
        var choices = master.DefaultChoices();
        var fromScenario = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (scenario is not null)
        {
            foreach (var (question, choice) in scenario.Presets)
            {
                choices[question] = choice;
                fromScenario.Add(question);
            }
        }

        foreach (var (questionCode, choiceCode) in selection.Choices)
        {
            var question = master.FindQuestion(questionCode);
            if (question?.Find(choiceCode) is null)
            {
                continue; // マスタに無い値は無視して既定値を使う
            }

            if (!string.Equals(choices.GetValueOrDefault(question.Code), choiceCode, StringComparison.OrdinalIgnoreCase))
            {
                fromScenario.Remove(question.Code);
            }

            choices[question.Code] = question.Find(choiceCode)!.Code;
        }

        return (choices, fromScenario);
    }

    /// <summary>
    /// 手順書に含める機能群と理由を決める（並びはマスタの表示順）。
    /// 選択 → シナリオ → 希望による自動追加 → 前提（requires）→ 共通 の順に集める。
    /// </summary>
    internal Dictionary<string, string> ResolveFeatures(GuideSelection selection, ScenarioDef? scenario,
        IReadOnlyDictionary<string, string> choices)
    {
        var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Add(string code, string reason)
        {
            var feature = master.FindFeature(code);
            if (feature is not null && !reasons.ContainsKey(feature.Code))
            {
                reasons[feature.Code] = reason;
            }
        }

        foreach (var code in selection.Features)
        {
            if (master.FindFeature(code) is { Selectable: true })
            {
                Add(code, "選択");
            }
        }

        if (scenario is not null)
        {
            foreach (var code in scenario.Features)
            {
                Add(code, $"シナリオ「{scenario.Name}」で使用");
            }
        }

        if (reasons.Count == 0)
        {
            throw new InvalidOperationException("機能群を 1 つ以上選んでください。");
        }

        foreach (var question in master.Questions)
        {
            if (choices.TryGetValue(question.Code, out var answer) && question.Find(answer) is { } choice)
            {
                foreach (var code in choice.AddsFeatures)
                {
                    Add(code, $"希望「{question.Text}: {choice.Text}」により追加");
                }
            }
        }

        // 前提の前提まで、増えなくなるまで繰り返す
        bool added;
        do
        {
            added = false;
            foreach (var code in reasons.Keys.ToList())
            {
                var feature = master.FindFeature(code)!;
                foreach (var required in feature.Requires.Where(r => !reasons.ContainsKey(r)))
                {
                    Add(required, $"「{DisplayName(feature)}」の前提");
                    added = true;
                }
            }
        }
        while (added);

        Add(FeatureDef.CommonCode, "すべての構成に共通");

        return master.Features
            .Where(f => reasons.ContainsKey(f.Code))
            .ToDictionary(f => f.Code, f => reasons[f.Code], StringComparer.OrdinalIgnoreCase);
    }

    private List<StepTemplate> SelectSteps(ScenarioDef? scenario, IReadOnlyDictionary<string, string> choices,
        IReadOnlySet<string> features)
    {
        var list = master.Steps
            .Where(s => features.Contains(s.FeatureCode) && Condition.Parse(s.When).Evaluate(choices, features))
            .ToList();

        if (scenario is not null)
        {
            list.AddRange(master.ScenarioSteps.Where(s =>
                string.Equals(s.ScenarioCode, scenario.Code, StringComparison.OrdinalIgnoreCase)
                && features.Contains(s.FeatureCode)
                && Condition.Parse(s.When).Evaluate(choices, features)));

            if (scenario.SourceUrl is not null)
            {
                list.Add(SourceStep(scenario));
            }
        }

        return list;
    }

    public const string SourceStepSuffix = ".source";

    /// <summary>公開情報から追加したシナリオには、出典を読み込む手順を事前準備の最初に入れる。</summary>
    internal static StepTemplate SourceStep(ScenarioDef scenario) => new()
    {
        Key = scenario.Code + SourceStepSuffix,
        FeatureCode = FeatureDef.CommonCode,
        ScenarioCode = scenario.Code,
        Phase = StepPhase.Preparation,
        SortNo = 5,
        Title = "参考にした公開事例（出典）を読み、自社の業務との違いを整理する",
        DocRef = LearnUrls.KeyFromUrl(scenario.SourceUrl) ?? scenario.SourceUrl,
        Minutes = 45,
        Body = $"""
            1. 出典「{scenario.SourceTitle}」を開き、対象業務・使っている製品・構成（データの置き場所、連携先、AI の使い方）を書き出す。
            2. 自社の業務と同じ点・違う点（利用者数、承認経路、扱うデータ、社外との関係）を表にする。
            3. 事例の構成のうち、今回まねる範囲と、まねない範囲（ライセンスや体制の都合で見送るもの）を決める。
            4. 違いを踏まえて、この手順書の「希望」の選び方が合っているかを見直す（合わなければ希望を変えて作り直す）。
            """,
        Check = "事例と自社の違いの一覧ができ、今回の構築範囲を関係者で合意できていること。",
    };

    // ------------------------------------------------------------------
    // 章立て
    // ------------------------------------------------------------------

    private void BuildChapters(GuideDocument guide, List<StepTemplate> templates, List<string> featureOrder,
        ISpecSnapshot snapshot, IReadOnlyDictionary<string, DocInfo> docs)
    {
        int FeatureRank(string code) => featureOrder.FindIndex(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase));

        var chapters = new List<GuideChapter>();

        chapters.Add(new GuideChapter
        {
            Title = "事前準備",
            Lead = "ライセンス・環境・データ ポリシーなど、作り始める前に済ませておく作業です。情報システム部門（管理者）の作業を含みます。",
            Steps = templates.Where(t => t.Phase == StepPhase.Preparation)
                .OrderBy(t => FeatureRank(t.FeatureCode)).ThenBy(t => t.SortNo)
                .Select(t => ToStep(t, snapshot, docs)).ToList(),
        });

        foreach (var code in featureOrder)
        {
            var feature = master.FindFeature(code)!;
            var steps = templates
                .Where(t => string.Equals(t.FeatureCode, code, StringComparison.OrdinalIgnoreCase)
                            && t.Phase is StepPhase.Build or StepPhase.Configure)
                .OrderBy(t => t.Phase).ThenBy(t => t.SortNo).ThenBy(t => t.IsScenarioStep)
                .Select(t => ToStep(t, snapshot, docs))
                .ToList();
            if (steps.Count == 0)
            {
                continue;
            }

            chapters.Add(new GuideChapter
            {
                Title = code == FeatureDef.CommonCode ? "共通設定" : DisplayName(feature) + " の構築",
                Lead = feature.Summary,
                FeatureCode = feature.Code,
                LicenseNote = feature.LicenseNote,
                IsPremium = feature.IsPremium,
                Steps = steps,
            });
        }

        chapters.Add(new GuideChapter
        {
            Title = "テストと展開",
            Lead = "作ったものを利用者の立場で確認し、公開・共有して業務に乗せるまでの作業です。",
            Steps = templates.Where(t => t.Phase == StepPhase.TestDeploy)
                .OrderBy(t => t.SortNo).ThenBy(t => FeatureRank(t.FeatureCode))
                .Select(t => ToStep(t, snapshot, docs)).ToList(),
        });

        chapters.Add(new GuideChapter
        {
            Title = "運用と保守",
            Lead = "使い始めた後に、定期的に行う確認と保守の作業です。",
            Steps = templates.Where(t => t.Phase == StepPhase.Operate)
                .OrderBy(t => FeatureRank(t.FeatureCode)).ThenBy(t => t.SortNo)
                .Select(t => ToStep(t, snapshot, docs)).ToList(),
        });

        var number = 0;
        foreach (var chapter in chapters.Where(c => c.Steps.Count > 0))
        {
            chapter.Number = ++number;
            for (var i = 0; i < chapter.Steps.Count; i++)
            {
                chapter.Steps[i].Number = $"{chapter.Number}-{i + 1}";
            }

            guide.Chapters.Add(chapter);
        }
    }

    private GuideStep ToStep(StepTemplate template, ISpecSnapshot snapshot, IReadOnlyDictionary<string, DocInfo> docs)
    {
        var feature = master.FindFeature(template.FeatureCode)!;
        return new GuideStep
        {
            Key = template.Key,
            Title = template.Title,
            Body = template.Body,
            Check = template.Check,
            Minutes = template.Minutes,
            FeatureCode = feature.Code,
            FeatureName = DisplayName(feature),
            Phase = template.Phase,
            IsScenarioStep = template.IsScenarioStep,
            ContentNote = template.ContentNote,
            Doc = ResolveSourceAware(template, snapshot, docs),
        };
    }

    /// <summary>シナリオの出典は目次に無くても「仕様変更」扱いにしない。</summary>
    private static GuideDocRef? ResolveSourceAware(StepTemplate template, ISpecSnapshot snapshot, IReadOnlyDictionary<string, DocInfo> docs)
    {
        var doc = ResolveDoc(template.DocRef, snapshot, docs);
        if (doc is not null && template.Key.EndsWith(SourceStepSuffix, StringComparison.Ordinal)
            && doc.Status is DocStatus.Missing or DocStatus.External or DocStatus.NotChecked)
        {
            doc.Status = DocStatus.Reference;
        }

        return doc;
    }

    /// <summary>手順が参照する公式ページを、内部に構築した最新の目次と照合する。</summary>
    internal static GuideDocRef? ResolveDoc(string? docRef, ISpecSnapshot snapshot, IReadOnlyDictionary<string, DocInfo> docs)
    {
        if (string.IsNullOrWhiteSpace(docRef))
        {
            return null;
        }

        var doc = new GuideDocRef { Key = docRef, Url = LearnUrls.ResolveDocUrl(docRef) };
        if (LearnUrls.IsExternal(docRef))
        {
            doc.Status = DocStatus.External;
            return doc;
        }

        if (snapshot.LatestRun is null)
        {
            doc.Status = DocStatus.NotChecked;
            return doc;
        }

        if (!docs.TryGetValue(docRef, out var info))
        {
            doc.Status = DocStatus.Missing;
            return doc;
        }

        doc.Status = info.IsCurrent ? DocStatus.Found : DocStatus.Removed;
        doc.Url = info.Url;
        doc.Title = info.PageTitle ?? info.TocTitle;
        doc.Breadcrumb = info.Breadcrumb;
        doc.MsDate = info.MsDate;
        doc.PrevMsDate = info.PrevMsDate;
        doc.Excerpt = info.Steps.Take(ExcerptLimit).Select(s => s.Text).ToList();
        doc.ExcerptHeading = info.Steps.FirstOrDefault()?.Heading;
        return doc;
    }

    // ------------------------------------------------------------------
    // 注意・最新仕様トピック・学習リソース
    // ------------------------------------------------------------------

    private void AddNotices(GuideDocument guide, IReadOnlyDictionary<string, string> choices, IReadOnlySet<string> features,
        ISpecSnapshot snapshot, DateTime now)
    {
        if (snapshot.LatestRun is null)
        {
            guide.Notices.Add(new GuideNotice
            {
                Level = "確認",
                Message = "最新仕様データがまだ取得されていません。公式ドキュメントとの照合・更新日・公式手順の抜粋・リリース計画は載っていません。［① 最新仕様の取込］で取得してから作り直すと反映されます。",
            });
        }
        else if (guide.SpecAsOf is { } asOf && (now - asOf).TotalDays > StaleSpecDays)
        {
            guide.Notices.Add(new GuideNotice
            {
                Level = "確認",
                Message = $"最新仕様データの取得日が {asOf:yyyy-MM-dd} で、{(int)(now - asOf).TotalDays} 日たっています。画面や手順が変わっている可能性があるため、取込をやり直すことを推奨します。",
            });
        }

        if (choices.TryGetValue("license", out var license) && license == "m365")
        {
            var premium = master.Features.Where(f => features.Contains(f.Code) && f.IsPremium).Select(DisplayName).ToList();
            premium.AddRange(master.Questions
                .Select(q => (q, c: q.Find(choices.GetValueOrDefault(q.Code))))
                .Where(x => x.c is { IsPremium: true })
                .Select(x => $"{x.q.Text}「{x.c!.Text}」"));
            if (premium.Count > 0)
            {
                guide.Notices.Add(new GuideNotice
                {
                    Level = "注意",
                    Message = "ライセンスの前提を「Microsoft 365 付属の範囲」にしていますが、次の要素は Premium などの追加ライセンスが必要です: "
                              + string.Join("、", premium) + "。購入するか、標準コネクタだけで組める構成に見直してください。",
                });
            }
        }

        foreach (var rule in master.Rules.OrderBy(r => r.SortNo))
        {
            if (Condition.Parse(rule.When).Evaluate(choices, features))
            {
                guide.Notices.Add(new GuideNotice { Level = rule.Level, Message = rule.Message });
            }
        }

        var problems = guide.AllSteps.Where(s => s.Doc is { Status: DocStatus.Removed or DocStatus.Missing }).ToList();
        if (problems.Count > 0)
        {
            guide.Notices.Add(new GuideNotice
            {
                Level = "仕様変更",
                Message = $"{problems.Count} 件の手順で、参照している公式ページが最新の目次に見つかりませんでした（手順 "
                          + string.Join("、", problems.Select(p => p.Number)) + "）。公式ドキュメントで移動先・後継機能を確認してください。",
            });
        }

        var updated = guide.AllSteps.Where(s => s.Doc?.IsUpdatedSincePrevious == true).ToList();
        if (updated.Count > 0)
        {
            guide.Notices.Add(new GuideNotice
            {
                Level = "更新",
                Message = $"{updated.Count} 件の手順で、公式ページが前回の取込以降に更新されています（手順 "
                          + string.Join("、", updated.Select(p => p.Number)) + "）。画面名や操作が変わっていないか、公式手順の抜粋と見比べてください。",
            });
        }
    }

    private void AddReleaseTopics(GuideDocument guide, IEnumerable<string> featureCodes, ISpecSnapshot snapshot, DateTime now,
        IReadOnlyDictionary<string, DocInfo> docs)
    {
        var features = featureCodes.Select(c => master.FindFeature(c)!).ToList();
        var products = features.SelectMany(f => f.ReleaseProducts).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (products.Count > 0)
        {
            var from = now.Date.AddMonths(-6);
            var items = snapshot.GetReleaseFeatures(products)
                .Where(r => r.KeyDate is null || r.KeyDate >= from || (r.GaDate is null && r.PreviewDate is not null))
                .GroupBy(r => r.ProductName, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => products.FindIndex(p => string.Equals(p, g.Key, StringComparison.OrdinalIgnoreCase)))
                .SelectMany(g => g.OrderByDescending(r => r.KeyDate ?? DateTime.MaxValue).Take(ReleaseTopicsPerProduct));

            foreach (var item in items)
            {
                guide.ReleaseTopics.Add(new GuideReleaseTopic
                {
                    Product = item.ProductName,
                    Feature = item.FeatureName,
                    Status = item.StatusText(now),
                    Area = item.InvestmentArea,
                    EnabledFor = item.EnabledFor,
                    Japan = item.JapanAvailability is null ? null : $"日本 {item.JapanAvailability}",
                    Summary = Spec.HtmlText.Truncate((item.BusinessValue ?? "").Replace('\n', ' '), 200),
                    KeyDate = item.KeyDate,
                });
            }
        }

        foreach (var feature in features.Where(f => f.Code != FeatureDef.CommonCode && f.ReleaseProducts.Count == 0))
        {
            guide.ReleaseNotCovered.Add(DisplayName(feature));
        }

        foreach (var feature in features.Where(f => f.WhatsNewDoc is not null))
        {
            var doc = ResolveDoc(feature.WhatsNewDoc, snapshot, docs)!;
            if (guide.WhatsNew.All(w => w.Key != doc.Key))
            {
                doc.Title ??= DisplayName(feature) + " の新機能";
                guide.WhatsNew.Add(doc);
            }
        }
    }

    private void AddLearning(GuideDocument guide, IEnumerable<string> featureCodes, ISpecSnapshot snapshot)
    {
        var products = featureCodes.Select(c => master.FindFeature(c)!)
            .Where(f => f.CatalogProduct is not null)
            .Select(f => f.CatalogProduct!)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var product in products)
        {
            foreach (var module in snapshot.GetModules(product, ModulesPerProduct))
            {
                if (guide.Learning.Any(l => l.Url == module.Url))
                {
                    continue;
                }

                guide.Learning.Add(new GuideLearning
                {
                    Product = product,
                    Title = module.Title,
                    Url = module.Url,
                    Minutes = module.DurationMinutes,
                    Levels = module.Levels,
                });
            }
        }
    }

    // ------------------------------------------------------------------

    /// <summary>「キャンバス アプリ」→「Power Apps キャンバス アプリ」のように、製品名が無ければ補う。</summary>
    public static string DisplayName(FeatureDef feature) =>
        feature.Brand.StartsWith("Power", StringComparison.Ordinal) && !feature.Name.Contains(feature.Brand, StringComparison.Ordinal)
            ? feature.Brand + " " + feature.Name
            : feature.Name;

    private static string MakeTitle(GuideDocument guide, ScenarioDef? scenario)
    {
        if (scenario is not null)
        {
            return $"{scenario.Name} 構築手順書";
        }

        var names = guide.Features.Where(f => f.Code != FeatureDef.CommonCode && f.Reason == "選択")
            .Select(f => ShortName(f.Name)).ToList();
        if (names.Count == 0)
        {
            names = guide.Features.Where(f => f.Code != FeatureDef.CommonCode).Select(f => ShortName(f.Name)).ToList();
        }

        var text = names.Count <= 4 ? string.Join("・", names) : string.Join("・", names.Take(4)) + " ほか";
        return $"{text} 構築手順書";
    }

    /// <summary>括弧書きの補足を落とした短い名前。</summary>
    private static string ShortName(string name)
    {
        var index = name.IndexOf('（');
        return index > 0 ? name[..index].Trim() : name;
    }
}
