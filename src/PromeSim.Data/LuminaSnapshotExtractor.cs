using System.Text.Encodings.Web;
using System.Text.Json;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;
using PromeSim.Core.Data;
using ActionSheet = Lumina.Excel.Sheets.Action;
using StatusSheet = Lumina.Excel.Sheets.Status;

namespace PromeSim.Data;

/// <summary>
/// 直接离线读取 FFXIV 客户端 sqpack 目录并生成版本化 JSON 快照，无需启动游戏或 Dalamud。
/// </summary>
public sealed class LuminaSnapshotExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ReadGameBuildVersion(string sqpackPath)
    {
        var gameDir = Directory.GetParent(sqpackPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var verFile = gameDir == null ? null : Path.Combine(gameDir.FullName, "ffxivgame.ver");
        if (verFile != null && File.Exists(verFile))
        {
            return File.ReadAllText(verFile).Trim();
        }

        return "unknown";
    }

    public GameDataSnapshot Extract(
        string sqpackPath,
        IReadOnlySet<byte>? jobFilter = null,
        IReadOnlySet<uint>? extraActionIds = null,
        IReadOnlySet<uint>? extraStatusIds = null)
    {
        if (!Directory.Exists(sqpackPath))
            throw new DirectoryNotFoundException($"找不到 FFXIV sqpack 目录：{sqpackPath}");

        var (gameData, language) = OpenGameData(sqpackPath);
        var snapshot = new GameDataSnapshot
        {
            GameBuildVersion = ReadGameBuildVersion(sqpackPath),
            Language = language.ToString(),
            ExtractedAtUtc = DateTimeOffset.UtcNow,
        };

        var actionSheet = gameData.GetExcelSheet<ActionSheet>(language)
            ?? throw new InvalidOperationException("无法读取 Action Excel 表");
        var transientSheet = gameData.GetExcelSheet<ActionTransient>(language);

        foreach (var row in actionSheet)
        {
            if (row.RowId == 0)
                continue;

            var name = row.Name.ExtractText();
            if (string.IsNullOrWhiteSpace(name) && (extraActionIds == null || !extraActionIds.Contains(row.RowId)))
                continue;

            var jobId = (byte)row.ClassJob.RowId;
            var explicitlyRequested = extraActionIds != null && extraActionIds.Contains(row.RowId);
            var isCombatCategory = row.ActionCategory.RowId is 2 or 3 or 4;

            if (!explicitlyRequested)
            {
                if (row.IsPvP)
                    continue;
                if (!row.IsPlayerAction && !isCombatCategory)
                    continue;
                if (jobFilter != null && jobFilter.Count > 0 && !jobFilter.Contains(jobId) && !row.IsRoleAction)
                    continue;
            }

            var description = string.Empty;
            var rawDescription = string.Empty;
            if (transientSheet != null && transientSheet.TryGetRow(row.RowId, out var transient))
            {
                description = transient.Description.ExtractText();
                rawDescription = transient.Description.ToMacroString();
            }

            snapshot.Actions[row.RowId] = new ActionRecord
            {
                Id = row.RowId,
                Name = name,
                ClassJobId = jobId,
                ClassJobLevel = row.ClassJobLevel,
                ActionCategoryId = (byte)row.ActionCategory.RowId,
                Cast100ms = row.Cast100ms,
                Recast100ms = row.Recast100ms,
                CooldownGroup = row.CooldownGroup,
                AdditionalCooldownGroup = row.AdditionalCooldownGroup,
                MaxCharges = row.MaxCharges,
                Range = row.Range,
                EffectRange = row.EffectRange,
                CastType = row.CastType,
                XAxisModifier = row.XAxisModifier,
                ActionComboId = row.ActionCombo.RowId,
                UnlockLinkId = row.UnlockLink.RowId,
                IsPlayerAction = row.IsPlayerAction,
                IsPvP = row.IsPvP,
                Description = description,
                RawDescription = rawDescription,
            };
        }

        var statusSheet = gameData.GetExcelSheet<StatusSheet>(language);
        if (statusSheet != null)
        {
            foreach (var row in statusSheet)
            {
                if (row.RowId == 0)
                    continue;

                var explicitlyRequested = extraStatusIds != null && extraStatusIds.Contains(row.RowId);
                var name = row.Name.ExtractText();
                if (!explicitlyRequested && string.IsNullOrWhiteSpace(name))
                    continue;

                if (extraStatusIds != null && extraStatusIds.Count > 0 && !explicitlyRequested)
                    continue;

                snapshot.Statuses[row.RowId] = new StatusRecord
                {
                    Id = row.RowId,
                    Name = name,
                    MaxStacks = row.MaxStacks,
                    StatusCategory = row.StatusCategory,
                    Description = row.Description.ExtractText(),
                };
            }
        }

        var traitSheet = gameData.GetExcelSheet<Trait>(language);
        var traitTransientSheet = gameData.GetExcelSheet<TraitTransient>(language);
        if (traitSheet != null)
        {
            foreach (var row in traitSheet)
            {
                if (row.RowId == 0)
                    continue;

                var jobId = (byte)row.ClassJob.RowId;
                if (jobFilter != null && jobFilter.Count > 0 && !jobFilter.Contains(jobId))
                    continue;

                var name = row.Name.ExtractText();
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                var desc = string.Empty;
                if (traitTransientSheet != null && traitTransientSheet.TryGetRow(row.RowId, out var tt))
                    desc = tt.Description.ExtractText();

                snapshot.Traits[row.RowId] = new TraitRecord
                {
                    Id = row.RowId,
                    Name = name,
                    ClassJobId = jobId,
                    Level = row.Level,
                    Description = desc,
                };
            }
        }

        var paramGrowSheet = gameData.GetExcelSheet<ParamGrow>(language);
        if (paramGrowSheet != null)
        {
            foreach (var row in paramGrowSheet)
            {
                if (row.RowId == 0 || row.RowId > 120)
                    continue;

                snapshot.ParamGrows[row.RowId] = new ParamGrowRecord
                {
                    Level = row.RowId,
                    BaseSpeed = row.BaseSpeed,
                    LevelModifier = row.LevelModifier,
                    HpModifier = row.HpModifier,
                    BaseMainStat = row.BaseSpeed, // ParamGrow.BaseSpeed 在 7.x 为同档次 Sub 基准，LevelModifier 为 DIV
                    BaseSubStat = row.BaseSpeed,
                };
            }
        }

        return snapshot;
    }

    public void SaveSnapshot(GameDataSnapshot snapshot, string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        File.WriteAllText(outputPath, json);
    }

    public static GameDataSnapshot LoadSnapshot(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GameDataSnapshot>(json, JsonOptions)
            ?? throw new InvalidOperationException($"快照反序列化失败：{path}");
    }

    private static (GameData GameData, Language Language) OpenGameData(string sqpackPath)
    {
        Language[] candidates =
        [
            Language.ChineseSimplified,
            Language.English,
            Language.Japanese,
        ];

        Exception? lastError = null;
        foreach (var lang in candidates)
        {
            try
            {
                var options = new LuminaOptions
                {
                    DefaultExcelLanguage = lang,
                    PanicOnSheetChecksumMismatch = false,
                };
                var gd = new GameData(sqpackPath, options);
                var sheet = gd.GetExcelSheet<ActionSheet>(lang);
                if (sheet != null && sheet.TryGetRow(31, out var heavySwing) && !string.IsNullOrWhiteSpace(heavySwing.Name.ExtractText()))
                {
                    return (gd, lang);
                }
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        throw new InvalidOperationException($"无法从 {sqpackPath} 以已知语言打开 Lumina Action 表。", lastError);
    }
}
