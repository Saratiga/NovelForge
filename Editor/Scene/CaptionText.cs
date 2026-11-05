namespace NovelForge.Editor
{
    // A text for the kit to place, with the key it translates by. A plain string has no key and stays as it is, so an
    // extension's texts keep compiling and take part only through NovelUiKit.Localize.
    public readonly struct CaptionText
    {
        public CaptionText(string text, string key)
        {
            Text = text;
            Key = key;
        }

        public string Text { get; }
        public string Key { get; }

        public static implicit operator CaptionText(string text) => new(text, null);
    }
}
