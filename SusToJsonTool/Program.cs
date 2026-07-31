using Sekai.MusicScoreMaker.Common;
using Sekai.MusicScoreMaker.Ingame.Models;
using Sekai.MusicScoreMaker.Ingame.Utilities;
using Sekai.Live;
using Sekai.SUS;
using Sekai;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            Options options = Options.Parse(args);
            if (options.ShowHelp)
            {
                Options.PrintHelp();
                return 0;
            }

            LiveSettingData.ToolIsMirror = options.Mirror;
            LiveSettingData.ToolShowPair = options.ShowPair;
            LiveBundleBuildData.ToolLongNoteComboBeat = options.LongNoteComboBeat;
            Converter.InvalidateLiveSettingCache();

            string sus = File.ReadAllText(options.InputPath);
            MusicScore score = new Converter().Convert(sus, options.ComboCountOnly || options.NeedCombo, options.Mirror);
            if (options.ComboCountOnly)
            {
                WriteText(options, LiveUtility.CalculateTotalComboCount(score).ToString(System.Globalization.CultureInfo.InvariantCulture));
                return 0;
            }

            MusicScoreMakerData data = new MusicScoreMakerData(score);
            data.RemoveOverlappingTraceGuideSingleNotes();
            string json = options.WrapRepository
                ? DeepCopyHelper.ToJsonString(new MusicScoreMakerRepository
                {
                    MusicScoreMakerData = data,
                    BaseMusicScoreId = options.BaseMusicScoreId,
                    BaseMusicDifficultyId = options.BaseMusicDifficultyId
                })
                : DeepCopyHelper.ToJsonString(data);
            WriteText(options, json);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void WriteText(Options options, string text)
    {
        if (string.IsNullOrEmpty(options.OutputPath))
        {
            Console.Out.Write(text);
        }
        else
        {
            File.WriteAllText(options.OutputPath, text);
        }
    }
}

internal sealed class Options
{
    public string InputPath { get; private set; } = "";
    public string OutputPath { get; private set; } = "";
    public bool Mirror { get; private set; }
    public bool NeedCombo { get; private set; }
    public bool ShowPair { get; private set; } = true;
    public int LongNoteComboBeat { get; private set; } = 8;
    public string BaseMusicScoreId { get; private set; }
    public int BaseMusicDifficultyId { get; private set; } = -1;
    public bool WrapRepository { get; private set; }
    public bool ComboCountOnly { get; private set; }
    public bool ShowHelp { get; private set; }

    public static Options Parse(string[] args)
    {
        Options options = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    options.ShowHelp = true;
                    break;
                case "-o":
                case "--output":
                    options.OutputPath = RequireValue(args, ref i, arg);
                    break;
                case "--mirror":
                    options.Mirror = true;
                    break;
                case "--no-combo":
                    options.NeedCombo = false;
                    break;
                case "--combo":
                    options.NeedCombo = true;
                    break;
                case "--no-pair":
                    options.ShowPair = false;
                    break;
                case "--repository":
                    options.WrapRepository = true;
                    break;
                case "--combo-count":
                    options.ComboCountOnly = true;
                    break;
                case "--combo-beat":
                    options.LongNoteComboBeat = int.Parse(RequireValue(args, ref i, arg), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--base-score-id":
                    options.BaseMusicScoreId = RequireValue(args, ref i, arg);
                    break;
                case "--base-difficulty-id":
                    options.BaseMusicDifficultyId = int.Parse(RequireValue(args, ref i, arg), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default:
                    if (arg.StartsWith("-", StringComparison.Ordinal))
                    {
                        throw new ArgumentException($"Unknown option: {arg}");
                    }
                    if (!string.IsNullOrEmpty(options.InputPath))
                    {
                        throw new ArgumentException("Only one input SUS path is supported.");
                    }
                    options.InputPath = arg;
                    break;
            }
        }
        if (!options.ShowHelp && string.IsNullOrEmpty(options.InputPath))
        {
            throw new ArgumentException("Input SUS path is required.");
        }
        return options;
    }

    public static void PrintHelp()
    {
        Console.WriteLine("Usage: dotnet run --project Tools/SusToJsonTool -- input.sus -o output.json");
        Console.WriteLine("Options: --mirror --combo --combo-count --combo-beat N --no-pair --repository --base-score-id ID --base-difficulty-id N");
    }

    private static string RequireValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"{option} requires a value.");
        }
        return args[++index];
    }
}
