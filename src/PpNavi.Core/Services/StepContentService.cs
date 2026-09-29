using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Spec;

namespace PpNavi.Core.Services;

/// <summary>
/// ⑦ 手順の内容更新。手順テンプレートが参照する MS Learn のページを最新にして、
/// 前回確認した内容と比べ、変わった手順の本文を公式の最新手順で更新する。
/// <list type="bullet">
/// <item>確認の基準（公式の手順・見出しのハッシュと最終更新日）を t_step_review に持つ。初回はその時点を基準にする</item>
/// <item>更新した本文は t_step_update に履歴として残し、有効な 1 件を手順書に使う。seed の本文にはいつでも戻せる</item>
/// <item>更新内容は JSON に書き出し・読み込みできる（別の PC への持ち出し・バックアップ用）</item>
/// </list>
/// 更新の本文はいつも seed の本文を土台に作るので、追記を繰り返しても公式手順が二重にならない。
/// </summary>
public sealed class StepContentService(StepUpdateRepository updates, SpecRepository specs)
{
    public const string OfficialHeader = "【MS Learn の最新手順";
    public const int MaxOfficialSteps = 20;

    /// <summary>「前の内容が分からないので確認するまで要確認」を表す基準ハッシュ。</summary>
    public const string UnreviewedHash = "UNREVIEWED";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    // ------------------------------------------------------------------
    // 差分の確認
    // ------------------------------------------------------------------

    /// <summary>
    /// 全手順（Learn のページを参照するもの）を公式の最新内容と照合する。
    /// 基準が無い手順は、いまの公式の内容を基準として登録する（seed はその時点の公式に沿って書いた、とみなす）。
    /// </summary>
    /// <param name="master">seed 由来のマスタ（更新を当てる前のもの）</param>
    public List<StepReviewRow> Check(MasterData master)
    {
        var reviews = updates.GetReviews();
        var active = updates.GetActiveUpdates();
        var rows = new List<StepReviewRow>();
        var steps = master.Steps.Concat(master.ScenarioSteps).Where(s => DocKeyOf(s) is not null).ToList();
        var docs = specs.GetDocDetails(steps.Select(s => DocKeyOf(s)!));   // 1 回でまとめて引く

        foreach (var step in steps)
        {
            var key = DocKeyOf(step)!;
            var feature = master.FindFeature(step.FeatureCode);
            docs.TryGetValue(key, out var doc);
            reviews.TryGetValue(step.Key, out var review);
            active.TryGetValue(step.Key, out var update);

            var status = StepReviewStatus.UpToDate;
            var isNew = false;
            if (doc?.DetailFetchedAt is null || doc.DetailStatus != "OK")
            {
                status = StepReviewStatus.NotFetched;
            }
            else
            {
                var hash = ContentHash(doc);
                if (!doc.IsCurrent)
                {
                    status = StepReviewStatus.Removed;
                }
                else if (review is null || !string.Equals(review.DocKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (doc.PrevMsDate is { } prev && doc.MsDate is { } now && prev.Date != now.Date)
                    {
                        // 初回でも、前回の取込から公式の更新日が変わっていれば、変わる前の内容は分からないので要確認にする
                        updates.SaveReview(step.Key, key, UnreviewedHash, prev);
                        review = new StepUpdateRepository.Review(step.Key, key, UnreviewedHash, prev, DateTime.Now);
                        status = StepReviewStatus.Changed;
                    }
                    else
                    {
                        // 初回（または参照先を付け替えた手順）は、いまの公式を基準にする
                        updates.SaveReview(step.Key, key, hash, doc.MsDate);
                        review = new StepUpdateRepository.Review(step.Key, key, hash, doc.MsDate, DateTime.Now);
                        isNew = true;
                    }
                }
                else if (!string.Equals(review.Hash, hash, StringComparison.Ordinal))
                {
                    status = StepReviewStatus.Changed;
                }
            }

            rows.Add(new StepReviewRow
            {
                StepKey = step.Key,
                Title = step.Title,
                FeatureName = feature is null ? step.FeatureCode : GuideBuilder.DisplayName(feature),
                ScenarioCode = step.ScenarioCode,
                DocKey = key,
                DocUrl = doc?.Url ?? LearnUrls.PageUrl(key),
                DocTitle = doc?.PageTitle ?? doc?.TocTitle,
                DocDate = doc?.MsDate,
                BaselineDate = review?.BaselineDate,
                ReviewedAt = review?.ReviewedAt,
                Status = status,
                IsNewBaseline = isNew,
                ActiveUpdate = update,
                OfficialSteps = doc?.Steps ?? [],
                OfficialHeadings = doc?.Headings ?? [],
            });
        }

        return rows
            .OrderBy(r => r.NeedsAttention ? 0 : r.Status == StepReviewStatus.NotFetched ? 1 : 2)
            .ThenBy(r => r.StepKey, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>手順が参照する Learn のページキー（外部 URL・参照なしは null）。</summary>
    public static string? DocKeyOf(StepTemplate step) =>
        string.IsNullOrWhiteSpace(step.DocRef) || LearnUrls.IsExternal(step.DocRef) ? null : step.DocRef;

    /// <summary>公式ページの「手順として意味のある部分」（番号付き手順と見出し）のハッシュ。更新日だけの変化では変わらない。</summary>
    public static string ContentHash(DocInfo doc)
    {
        var text = new StringBuilder();
        foreach (var heading in doc.Headings)
        {
            text.Append('H').Append(heading.Level).Append(':').Append(heading.Text.Trim()).Append('\n');
        }

        foreach (var step in doc.Steps)
        {
            text.Append("S:").Append(step.Heading?.Trim()).Append('|').Append(step.Text.Trim()).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // ------------------------------------------------------------------
    // 本文の作成
    // ------------------------------------------------------------------

    /// <summary>
    /// 公式の最新手順から、更新後の本文を作る。
    /// 追記 = seed の本文の後ろに公式手順を付ける。置き換え = 公式手順だけにする。
    /// 公式ページに番号付き手順が無ければ、見出しの一覧を載せる。
    /// </summary>
    public static string BuildBody(StepTemplate seedStep, StepReviewRow row, string mode)
    {
        var official = new StringBuilder();
        official.Append(OfficialHeader);
        official.Append(row.DocDate is { } date ? $"（公式の最終更新 {date:yyyy-MM-dd}）" : "");
        official.Append("】").Append(row.DocTitle is null ? "" : " " + row.DocTitle).Append('\n');

        if (row.OfficialSteps.Count > 0)
        {
            string? heading = null;
            var number = 0;
            foreach (var step in row.OfficialSteps.Take(MaxOfficialSteps))
            {
                if (step.Heading is not null && step.Heading != heading)
                {
                    official.Append('〔').Append(step.Heading).Append("〕\n");
                    heading = step.Heading;
                    number = 0; // 見出しごとに番号を振り直す（手順書の表示と合わせる）
                }

                official.Append(++number).Append(". ").Append(step.Text).Append('\n');
            }

            if (row.OfficialSteps.Count > MaxOfficialSteps)
            {
                official.Append($"（ほか {row.OfficialSteps.Count - MaxOfficialSteps} 手順は公式ページを参照）\n");
            }
        }
        else if (row.OfficialHeadings.Count > 0)
        {
            official.Append("公式ページの構成（番号付きの手順はありません）:\n");
            foreach (var heading in row.OfficialHeadings.Take(MaxOfficialSteps))
            {
                official.Append(heading.Level == 3 ? "   ・" : "・").Append(heading.Text).Append('\n');
            }
        }
        else
        {
            official.Append("公式ページから手順を取り出せませんでした。公式ページを参照してください。\n");
        }

        return mode == StepUpdateRecord.ReplaceMode
            ? official.ToString().TrimEnd()
            : seedStep.Body.TrimEnd() + "\n\n" + official.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------
    // 反映・確認済み・元に戻す
    // ------------------------------------------------------------------

    /// <summary>更新を保存し、確認の基準をいまの公式の内容にする。</summary>
    public int Apply(StepReviewRow row, string mode, string title, string body, string? check, string? note)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            throw new ArgumentException("手順名と本文を入れてください。");
        }

        var id = updates.Apply(new StepUpdateRecord
        {
            StepKey = row.StepKey,
            Mode = mode,
            Title = title.Trim(),
            Body = body.Replace("\r\n", "\n").Trim(),
            Check = string.IsNullOrWhiteSpace(check) ? null : check.Trim(),
            DocKey = row.DocKey,
            DocUrl = row.DocUrl,
            DocDate = row.DocDate,
            Note = note,
            CreatedAt = DateTime.Now,
        });
        AcceptCurrent(row);
        return id;
    }

    /// <summary>本文は変えずに「公式の変更を確認した」ことにする（基準をいまの公式にする）。</summary>
    public void AcceptCurrent(StepReviewRow row)
    {
        var doc = specs.GetDocDetail(row.DocKey)
                  ?? throw new InvalidOperationException("公式ページの本文が未取得です。先に最新を取得してください。");
        updates.SaveReview(row.StepKey, row.DocKey, ContentHash(doc), doc.MsDate);
    }

    public int Revert(string stepKey) => updates.Revert(stepKey);

    /// <summary>seed のマスタに、有効な更新を当てたマスタを返す（手順書の生成に使う）。</summary>
    public static MasterData ApplyTo(MasterData master, IReadOnlyDictionary<string, StepUpdateRecord> active)
    {
        if (active.Count == 0)
        {
            return master;
        }

        StepTemplate Replace(StepTemplate step) =>
            active.TryGetValue(step.Key, out var update)
                ? step.WithContent(update.Title, update.Body, update.Check, update.GuideNote)
                : step;

        for (var i = 0; i < master.Steps.Count; i++)
        {
            master.Steps[i] = Replace(master.Steps[i]);
        }

        for (var i = 0; i < master.ScenarioSteps.Count; i++)
        {
            master.ScenarioSteps[i] = Replace(master.ScenarioSteps[i]);
        }

        return master;
    }

    // ------------------------------------------------------------------
    // JSON
    // ------------------------------------------------------------------

    public string ExportJson()
    {
        var export = new StepUpdateExport
        {
            ExportedAt = DateTime.Now,
            Updates = updates.GetActiveUpdates().Values.OrderBy(u => u.StepKey, StringComparer.Ordinal).Select(u => new StepUpdateExportItem
            {
                StepKey = u.StepKey,
                Mode = u.Mode,
                Title = u.Title,
                Body = u.Body,
                Check = u.Check,
                DocKey = u.DocKey,
                DocUrl = u.DocUrl,
                DocDate = u.DocDate,
                Note = u.Note,
                CreatedAt = u.CreatedAt,
            }).ToList(),
        };
        return JsonSerializer.Serialize(export, JsonOptions);
    }

    /// <summary>JSON の更新を取り込む。マスタに無い手順は飛ばす。戻り値は（取り込んだ数, 飛ばした手順キー）。</summary>
    public (int Imported, List<string> Skipped) ImportJson(MasterData master, string json)
    {
        var data = JsonSerializer.Deserialize<StepUpdateExport>(json, JsonOptions)
                   ?? throw new InvalidDataException("JSON を読み込めませんでした。");
        var known = master.Steps.Concat(master.ScenarioSteps).Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var imported = 0;
        var skipped = new List<string>();
        foreach (var item in data.Updates)
        {
            if (!known.Contains(item.StepKey) || string.IsNullOrWhiteSpace(item.Body) || string.IsNullOrWhiteSpace(item.Title))
            {
                skipped.Add(item.StepKey);
                continue;
            }

            updates.Apply(new StepUpdateRecord
            {
                StepKey = item.StepKey,
                Mode = StepUpdateRecord.ImportMode,
                Title = item.Title,
                Body = item.Body,
                Check = item.Check,
                DocKey = item.DocKey,
                DocUrl = item.DocUrl,
                DocDate = item.DocDate,
                Note = $"JSON から読み込み（元: {item.Mode}・{item.CreatedAt:yyyy-MM-dd}）",
                CreatedAt = DateTime.Now,
            });
            imported++;
        }

        return (imported, skipped);
    }
}
