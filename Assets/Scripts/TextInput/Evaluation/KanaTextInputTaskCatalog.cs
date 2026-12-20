using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// 文字入力評価用の課題セット（自然ひらがな文・固定seedランダム文字列）、
/// 使用可能文字検証、および方式順・課題割当の均衡化プリセットを提供します。
/// </summary>
public static class KanaTextInputTaskCatalog
{
    public const string DefaultBasicSetId = "basic_hiragana_v1";

    /// <summary>
    /// 全方式で確実に入力可能な基本ひらがな46文字（清音のみ・濁点/半濁点/小文字/長音/句読点/空白を除く）。
    /// </summary>
    public const string BasicHiraganaCharacters =
        "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをん";

    private static readonly KanaEvaluationTaskItem[] DefaultPracticeSentences =
    {
        new KanaEvaluationTaskItem("P_SENT_01", DefaultBasicSetId, KanaEvaluationMode.Practice, "あしたははやくおきます", 0, true),
        new KanaEvaluationTaskItem("P_SENT_02", DefaultBasicSetId, KanaEvaluationMode.Practice, "あおいそらをみわたす", 0, true),
    };

    /// <summary>
    /// クイック実演・簡易評価向けの短い単語課題（基本ひらがな46文字のみ、3〜5文字）。
    /// </summary>
    private static readonly KanaEvaluationTaskItem[] DefaultShortWords =
    {
        new KanaEvaluationTaskItem("W_SHORT_01", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "さくら", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_02", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "ひまわり", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_03", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "たけのこ", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_04", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "あさひ", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_05", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "ゆきやま", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_06", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "なつやすみ", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_07", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "うみねこ", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_08", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "ほたる", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_09", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "やまみち", 0, false),
        new KanaEvaluationTaskItem("W_SHORT_10", DefaultBasicSetId, KanaEvaluationMode.ShortWord, "はつゆき", 0, false),
    };

    private static readonly KanaEvaluationTaskItem[] DefaultProductionSentences =
    {
        new KanaEvaluationTaskItem("S_BASIC_01", DefaultBasicSetId, KanaEvaluationMode.Sentence, "うみのちかくをあるきます", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_02", DefaultBasicSetId, KanaEvaluationMode.Sentence, "あたらしいほんをよみます", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_03", DefaultBasicSetId, KanaEvaluationMode.Sentence, "やまのうえからまちをみる", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_04", DefaultBasicSetId, KanaEvaluationMode.Sentence, "きれいなはなをかいます", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_05", DefaultBasicSetId, KanaEvaluationMode.Sentence, "まいにちすこしあるきます", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_06", DefaultBasicSetId, KanaEvaluationMode.Sentence, "あきのかおりをたのしむ", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_07", DefaultBasicSetId, KanaEvaluationMode.Sentence, "よるのほしをみてあるく", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_08", DefaultBasicSetId, KanaEvaluationMode.Sentence, "かわのほとりをはしります", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_09", DefaultBasicSetId, KanaEvaluationMode.Sentence, "いえにかえりやすみます", 0, false),
        new KanaEvaluationTaskItem("S_BASIC_10", DefaultBasicSetId, KanaEvaluationMode.Sentence, "さくらのはなをみにいく", 0, false),
    };

    private static readonly int[] DefaultRandomSeeds =
    {
        202601, 202602, 202603, 202604, 202605, 202606,
        202607, 202608, 202609, 202610, 202611, 202612
    };

    public static HashSet<char> CreateBasicHiraganaCharSet()
    {
        HashSet<char> set = new HashSet<char>();
        for (int i = 0; i < BasicHiraganaCharacters.Length; i++)
            set.Add(BasicHiraganaCharacters[i]);
        return set;
    }

    public static IReadOnlyList<KanaEvaluationTaskItem> GetDefaultPracticeSentences()
    {
        return DefaultPracticeSentences;
    }

    public static IReadOnlyList<KanaEvaluationTaskItem> GetDefaultShortWords()
    {
        return DefaultShortWords;
    }

    public static IReadOnlyList<KanaEvaluationTaskItem> GetDefaultProductionSentences()
    {
        return DefaultProductionSentences;
    }

    /// <summary>
    /// 事前確定した固定seedから決定論的なランダムひらがな文字列課題一覧を生成します。
    /// プラットフォームやランタイムに依存しないxorshift32を使用し、同一seed・同一文字集合なら常に同一文字列を返します。
    /// </summary>
    public static List<KanaEvaluationTaskItem> BuildDefaultRandomTasks(
        int length = 6,
        string allowedCharacters = BasicHiraganaCharacters,
        string setId = DefaultBasicSetId)
    {
        int safeLen = Math.Max(1, length);
        string pool = string.IsNullOrEmpty(allowedCharacters) ? BasicHiraganaCharacters : allowedCharacters;
        List<KanaEvaluationTaskItem> result = new List<KanaEvaluationTaskItem>(DefaultRandomSeeds.Length);

        for (int i = 0; i < DefaultRandomSeeds.Length; i++)
        {
            int seed = DefaultRandomSeeds[i];
            string text = GenerateDeterministicRandomString(pool, safeLen, seed);
            result.Add(new KanaEvaluationTaskItem(
                $"R_BASIC_{i + 1:D2}",
                setId,
                KanaEvaluationMode.RandomString,
                text,
                seed,
                false));
        }

        return result;
    }

    /// <summary>
    /// 固定seedから決定論的にランダム文字列を生成します（連続同一文字を抑制）。
    /// </summary>
    public static string GenerateDeterministicRandomString(string allowedCharacters, int length, int seed)
    {
        if (string.IsNullOrEmpty(allowedCharacters) || length <= 0)
            return string.Empty;

        uint state = (uint)seed;
        if (state == 0)
            state = 2463534242u;

        StringBuilder sb = new StringBuilder(length);
        int poolLen = allowedCharacters.Length;
        char prev = '\0';

        for (int i = 0; i < length; i++)
        {
            state = NextXorShift32(state);
            int idx = (int)(state % (uint)poolLen);
            char ch = allowedCharacters[idx];

            if (poolLen > 1 && ch == prev)
            {
                idx = (idx + 1) % poolLen;
                ch = allowedCharacters[idx];
            }

            sb.Append(ch);
            prev = ch;
        }

        return sb.ToString();
    }

    private static uint NextXorShift32(uint x)
    {
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return x;
    }

    /// <summary>
    /// 課題文字列が、指定された使用可能文字集合のみで構成されているかを検証します。
    /// 非対応文字が含まれる場合は false と非対応文字リストを返します。
    /// </summary>
    public static bool ValidateTaskCharacters(
        string targetText,
        HashSet<char> supportedCharacters,
        out List<char> unsupportedCharacters)
    {
        unsupportedCharacters = new List<char>();
        if (string.IsNullOrEmpty(targetText))
            return true;

        if (supportedCharacters == null || supportedCharacters.Count == 0)
        {
            for (int i = 0; i < targetText.Length; i++)
            {
                if (!unsupportedCharacters.Contains(targetText[i]))
                    unsupportedCharacters.Add(targetText[i]);
            }
            return false;
        }

        string normalized = KanaTextInputMetrics.NormalizeNfc(targetText);
        for (int i = 0; i < normalized.Length; i++)
        {
            char c = normalized[i];
            if (!supportedCharacters.Contains(c) && !unsupportedCharacters.Contains(c))
                unsupportedCharacters.Add(c);
        }

        return unsupportedCharacters.Count == 0;
    }

    /// <summary>
    /// 2方式（AB/BA）または3方式（全6順序）の均衡化用方式順リストを返します。
    /// </summary>
    public static List<string[]> GetCounterbalancedMethodOrders(IReadOnlyList<string> methods)
    {
        List<string[]> orders = new List<string[]>();
        if (methods == null || methods.Count == 0)
            return orders;

        if (methods.Count == 1)
        {
            orders.Add(new[] { methods[0] });
            return orders;
        }

        if (methods.Count == 2)
        {
            orders.Add(new[] { methods[0], methods[1] });
            orders.Add(new[] { methods[1], methods[0] });
            return orders;
        }

        // 3方式以上は先頭3方式の全6順列を生成（3方式実験の均衡化に対応）
        string a = methods[0];
        string b = methods[1];
        string c = methods[2];
        orders.Add(new[] { a, b, c });
        orders.Add(new[] { a, c, b });
        orders.Add(new[] { b, a, c });
        orders.Add(new[] { b, c, a });
        orders.Add(new[] { c, a, b });
        orders.Add(new[] { c, b, a });
        return orders;
    }

    /// <summary>
    /// セッション設定に基づき、方式間で本番課題が重複しない試行スケジュールを構築します。
    /// 同一参加者への課題再提示による記憶効果を避けるため、方式ごとに異なる本番課題スライスを割り当てます。
    /// </summary>
    public static List<KanaScheduledTrial> BuildSessionSchedule(
        KanaEvaluationSessionConfig config,
        int sentenceBlockOffset = 0,
        int randomBlockOffset = 0,
        int shortWordBlockOffset = 0)
    {
        List<KanaScheduledTrial> schedule = new List<KanaScheduledTrial>();
        if (config == null || config.method_order == null || config.method_order.Length == 0)
            return schedule;

        IReadOnlyList<KanaEvaluationTaskItem> practicePool = GetDefaultPracticeSentences();
        IReadOnlyList<KanaEvaluationTaskItem> shortWordPool = GetDefaultShortWords();
        IReadOnlyList<KanaEvaluationTaskItem> sentencePool = GetDefaultProductionSentences();
        List<KanaEvaluationTaskItem> randomPool = BuildDefaultRandomTasks(
            config.random_string_length,
            BasicHiraganaCharacters,
            string.IsNullOrEmpty(config.task_set_id) ? DefaultBasicSetId : config.task_set_id);

        int practiceCount = Math.Max(0, config.practice_sentence_count);
        int shortWordCount = Math.Max(0, config.production_short_word_count);
        int sentenceCount = Math.Max(0, config.production_sentence_count);
        int randomCount = Math.Max(0, config.production_random_count);

        int shortWordCursor = shortWordPool.Count > 0 ? ModPositive(shortWordBlockOffset, shortWordPool.Count) : 0;
        int sentenceCursor = sentencePool.Count > 0 ? ModPositive(sentenceBlockOffset, sentencePool.Count) : 0;
        int randomCursor = randomPool.Count > 0 ? ModPositive(randomBlockOffset, randomPool.Count) : 0;
        int orderIndex = 1;

        for (int m = 0; m < config.method_order.Length; m++)
        {
            string methodId = config.method_order[m];
            if (string.IsNullOrWhiteSpace(methodId))
                continue;

            // 1. 練習課題（方式ごとに練習専用文を提示）
            for (int p = 0; p < practiceCount && practicePool.Count > 0; p++)
            {
                KanaEvaluationTaskItem src = practicePool[p % practicePool.Count];
                schedule.Add(new KanaScheduledTrial
                {
                    trial_order = orderIndex++,
                    method_id = methodId,
                    task = CloneTask(src)
                });
            }

            // 2. 短い単語課題（実演・簡易評価用：方式間で重複しないスライス）
            for (int w = 0; w < shortWordCount && shortWordPool.Count > 0; w++)
            {
                KanaEvaluationTaskItem src = shortWordPool[shortWordCursor % shortWordPool.Count];
                shortWordCursor++;
                schedule.Add(new KanaScheduledTrial
                {
                    trial_order = orderIndex++,
                    method_id = methodId,
                    task = CloneTask(src)
                });
            }

            // 3. 本番文章課題（方式間で重複しないスライス）
            for (int s = 0; s < sentenceCount && sentencePool.Count > 0; s++)
            {
                KanaEvaluationTaskItem src = sentencePool[sentenceCursor % sentencePool.Count];
                sentenceCursor++;
                schedule.Add(new KanaScheduledTrial
                {
                    trial_order = orderIndex++,
                    method_id = methodId,
                    task = CloneTask(src)
                });
            }

            // 4. 本番ランダム文字列課題（方式間で重複しないスライス）
            for (int r = 0; r < randomCount && randomPool.Count > 0; r++)
            {
                KanaEvaluationTaskItem src = randomPool[randomCursor % randomPool.Count];
                randomCursor++;
                schedule.Add(new KanaScheduledTrial
                {
                    trial_order = orderIndex++,
                    method_id = methodId,
                    task = CloneTask(src)
                });
            }
        }

        return schedule;
    }

    private static KanaEvaluationTaskItem CloneTask(KanaEvaluationTaskItem src)
    {
        return new KanaEvaluationTaskItem(
            src.task_id,
            src.set_id,
            src.mode,
            src.target_text,
            src.seed,
            src.is_practice);
    }

    private static int ModPositive(int value, int modulo)
    {
        int r = value % modulo;
        return r < 0 ? r + modulo : r;
    }
}
