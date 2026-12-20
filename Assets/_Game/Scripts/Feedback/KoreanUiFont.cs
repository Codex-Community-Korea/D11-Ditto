using UnityEngine;

internal static class KoreanUiFont
{
    private static readonly string[] Families =
        { "Batang", "Malgun Gothic", "AppleMyungjo", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Serif KR" };

    internal static Font Create(string sample)
    {
        const int size = 20;
        foreach (string family in Families)
        {
            Font font = Font.CreateDynamicFontFromOSFont(family, size);
            if (font == null)
                continue;

            font.RequestCharactersInTexture(sample, size, FontStyle.Normal);
            bool supportsSample = true;
            foreach (char character in sample)
            {
                if (char.IsWhiteSpace(character) || font.GetCharacterInfo(character, out _, size, FontStyle.Normal))
                    continue;

                supportsSample = false;
                break;
            }
            if (supportsSample)
                return font;

            Object.Destroy(font);
        }
        return Font.CreateDynamicFontFromOSFont(Families, size);
    }
}
