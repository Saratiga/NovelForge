namespace NovelForge.Runtime
{
    // Source location of a script construct, for error messages. Follows the ScriptPosition
    // convention (plain struct with public fields) so callers can set fields directly.
    public struct SourceRef
    {
        public string File;
        public int Line;
        public int Column;
    }
}
