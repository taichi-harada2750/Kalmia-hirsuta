using System.Collections.Generic;

/// <summary>
/// ひらがなの濁点・半濁点および小文字変換を行う純粋ロジッククラスです。
/// サロゲートペアおよび選択範囲を破壊しない安全な文字列編集を提供します。
/// </summary>
public static class KanaTextTransformer
{
    private static readonly Dictionary<char, char> DakutenMap = new Dictionary<char, char>
    {
        // か行
        { 'か', 'が' }, { 'が', 'か' },
        { 'き', 'ぎ' }, { 'ぎ', 'き' },
        { 'く', 'ぐ' }, { 'ぐ', 'く' },
        { 'け', 'げ' }, { 'げ', 'け' },
        { 'こ', 'ご' }, { 'ご', 'こ' },

        // さ行
        { 'さ', 'ざ' }, { 'ざ', 'さ' },
        { 'し', 'じ' }, { 'じ', 'し' },
        { 'す', 'ず' }, { 'ず', 'す' },
        { 'せ', 'ぜ' }, { 'ぜ', 'せ' },
        { 'そ', 'ぞ' }, { 'ぞ', 'そ' },

        // た行
        { 'た', 'だ' }, { 'だ', 'た' },
        { 'ち', 'ぢ' }, { 'ぢ', 'ち' },
        { 'つ', 'づ' }, { 'づ', 'つ' },
        { 'て', 'で' }, { 'で', 'て' },
        { 'と', 'ど' }, { 'ど', 'と' },

        // は行（清音 → 濁音 → 半濁音 → 清音）
        { 'は', 'ば' }, { 'ば', 'ぱ' }, { 'ぱ', 'は' },
        { 'ひ', 'び' }, { 'び', 'ぴ' }, { 'ぴ', 'ひ' },
        { 'ふ', 'ぶ' }, { 'ぶ', 'ぷ' }, { 'ぷ', 'ふ' },
        { 'へ', 'べ' }, { 'べ', 'ぺ' }, { 'ぺ', 'へ' },
        { 'ほ', 'ぼ' }, { 'ぼ', 'ぽ' }, { 'ぽ', 'ほ' },

        // う
        { 'う', 'ゔ' }, { 'ゔ', 'う' },
    };

    private static readonly Dictionary<char, char> SmallKanaMap = new Dictionary<char, char>
    {
        { 'あ', 'ぁ' }, { 'ぁ', 'あ' },
        { 'い', 'ぃ' }, { 'ぃ', 'い' },
        { 'う', 'ぅ' }, { 'ぅ', 'う' },
        { 'え', 'ぇ' }, { 'ぇ', 'え' },
        { 'お', 'ぉ' }, { 'ぉ', 'お' },
        { 'つ', 'っ' }, { 'っ', 'つ' },
        { 'や', 'ゃ' }, { 'ゃ', 'や' },
        { 'ゆ', 'ゅ' }, { 'ゅ', 'ゆ' },
        { 'よ', 'ょ' }, { 'ょ', 'よ' },
        { 'わ', 'ゎ' }, { 'ゎ', 'わ' },
    };

    public static bool TryToggleDakutenChar(char source, out char converted)
    {
        return DakutenMap.TryGetValue(source, out converted);
    }

    public static bool TryToggleSmallKanaChar(char source, out char converted)
    {
        return SmallKanaMap.TryGetValue(source, out converted);
    }

    /// <summary>
    /// 指定された選択範囲・キャレット位置の直前1文字に濁点/半濁点トグルを適用します。
    /// 範囲選択中・先頭・サロゲートペア直後・対象外文字の場合は変更せず false を返します。
    /// </summary>
    public static bool TryToggleDakutenAtCaret(
        string text,
        int selectionStart,
        int selectionEnd,
        out string updatedText,
        out int updatedCaret)
    {
        return TryTransformPreviousChar(text, selectionStart, selectionEnd, DakutenMap, out updatedText, out updatedCaret);
    }

    /// <summary>
    /// 指定された選択範囲・キャレット位置の直前1文字に小文字トグルを適用します。
    /// 範囲選択中・先頭・サロゲートペア直後・対象外文字の場合は変更せず false を返します。
    /// </summary>
    public static bool TryToggleSmallKanaAtCaret(
        string text,
        int selectionStart,
        int selectionEnd,
        out string updatedText,
        out int updatedCaret)
    {
        return TryTransformPreviousChar(text, selectionStart, selectionEnd, SmallKanaMap, out updatedText, out updatedCaret);
    }

    private static bool TryTransformPreviousChar(
        string text,
        int selectionStart,
        int selectionEnd,
        Dictionary<char, char> map,
        out string updatedText,
        out int updatedCaret)
    {
        updatedText = text ?? string.Empty;
        updatedCaret = selectionStart;

        if (string.IsNullOrEmpty(text))
            return false;

        int start = selectionStart < selectionEnd ? selectionStart : selectionEnd;
        int end = selectionStart < selectionEnd ? selectionEnd : selectionStart;

        if (start < 0) start = 0;
        if (end > text.Length) end = text.Length;
        if (start > text.Length) start = text.Length;

        // 範囲選択中は選択内容を破壊しないため変換しない
        if (start != end || start <= 0)
            return false;

        int targetIndex = start - 1;
        char targetChar = text[targetIndex];

        // サロゲートペアの一部は変更しない
        if (char.IsSurrogate(targetChar))
            return false;

        if (!map.TryGetValue(targetChar, out char converted))
            return false;

        char[] chars = text.ToCharArray();
        chars[targetIndex] = converted;
        updatedText = new string(chars);
        updatedCaret = start;
        return true;
    }
}
