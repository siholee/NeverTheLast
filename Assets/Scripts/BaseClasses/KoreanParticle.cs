namespace BaseClasses
{
    /// <summary>한글 이름의 마지막 음절에 맞춰 조사를 붙인다.</summary>
    public static class KoreanParticle
    {
        public static string With(object text, string consonant, string vowel)
        {
            string value = text?.ToString() ?? "";
            int end = value.Length - 1;
            while (end >= 0 && (char.IsWhiteSpace(value[end]) || "'’”)]}>」』".Contains(value[end].ToString()))) end--;
            char last = end >= 0 ? value[end] : '\0';
            bool batchim = last >= '가' && last <= '힣' && (last - '가') % 28 != 0;
            return value + (batchim ? consonant : vowel);
        }
    }
}
