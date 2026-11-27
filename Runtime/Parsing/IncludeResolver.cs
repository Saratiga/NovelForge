using System;
using System.Collections.Generic;
using System.IO;

namespace NovelForge.Runtime
{
    // One entry script plus everything it includes, merged into a single statement tree (spec §3.9).
    // Sources keeps each file's raw lines so the compiler can give every command its (file, line)
    // and recover comments/SegmentHash text from the file the command actually came from.
    public sealed class ResolvedScript
    {
        public ParsedScript Parsed { get; }

        // Files in merge order, the entry first. The entry is null only when the caller passed no file name.
        public IReadOnlyList<string> Files { get; }

        // Files without the entry, in the order they were included.
        public IReadOnlyList<string> IncludedFiles { get; }

        public IReadOnlyDictionary<string, IReadOnlyList<string>> Sources { get; }

        public ResolvedScript(ParsedScript parsed, IEnumerable<string> files,
            IReadOnlyDictionary<string, IReadOnlyList<string>> sources)
        {
            Parsed = parsed ?? throw new ArgumentNullException(nameof(parsed));
            Files = Copy(files);
            Sources = sources ?? throw new ArgumentNullException(nameof(sources));

            var included = new List<string>(Math.Max(0, Files.Count - 1));
            for (int i = 1; i < Files.Count; i++)
                included.Add(Files[i]);
            IncludedFiles = included.ToArray();
        }

        private static IReadOnlyList<string> Copy(IEnumerable<string> files) =>
            files == null ? Array.Empty<string>() : new List<string>(files).ToArray();
    }

    // Resolves 'include "file"' directives by parsing every file and splicing its statements in at
    // the include's position, so the entry and all transitively included files compile into one
    // script. Rules (spec §3.9, Ruling 1):
    //  - an include is allowed only before any other statement of its file (the parser enforces it);
    //  - includes are transitive and the same file is included once;
    //  - a cycle, a file the loader cannot read, a duplicate label or a duplicate function is a
    //    ParseException located in the file that caused it.
    public static class IncludeResolver
    {
        private static readonly List<Statement> NoStatements = new List<Statement>();

        // entryFile is used both as the SourceRef.File of the entry and as the base of relative
        // include paths. loadInclude receives the resolved path (relative includes are resolved from
        // the including file's directory) and returns that file's source text.
        public static ResolvedScript Resolve(string entrySource, string entryFile, Func<string, string> loadInclude) =>
            Resolve(entrySource, entryFile, loadInclude, null);

        // Same, but touchedFiles receives the entry and every file that was read, even when a later
        // error aborts the merge. The importer uses it to register dependencies for files that were
        // part of a script that failed to compile.
        public static ResolvedScript Resolve(string entrySource, string entryFile, Func<string, string> loadInclude,
            ICollection<string> touchedFiles)
        {
            if (entrySource == null)
                throw new ArgumentNullException(nameof(entrySource));

            var files = touchedFiles ?? new List<string>();
            var resolution = new Resolution(loadInclude, files);
            return resolution.Run(entrySource, entryFile);
        }

        // Joins an include path with the including file's directory and collapses '.'/'..' segments.
        // Kept free of the file system so the resolver works the same for asset and absolute paths.
        internal static string ResolvePath(string includingFile, string includePath)
        {
            if (string.IsNullOrEmpty(includePath))
                return includePath;

            string path = includePath.Replace('\\', '/');
            if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(includingFile))
            {
                string directory = Path.GetDirectoryName(includingFile);
                if (!string.IsNullOrEmpty(directory))
                    path = directory.Replace('\\', '/') + "/" + path;
            }
            return Normalize(path);
        }

        private static string Normalize(string path)
        {
            string prefix = string.Empty;
            if (path.StartsWith("/", StringComparison.Ordinal))
            {
                prefix = "/";
            }
            else if (path.Length >= 2 && path[1] == ':')
            {
                prefix = path.Substring(0, 2);
                path = path.Substring(2);
            }

            var segments = new List<string>();
            foreach (string segment in path.Split('/'))
            {
                if (segment.Length == 0 || segment == ".")
                    continue;
                if (segment == "..")
                {
                    if (segments.Count > 0 && segments[segments.Count - 1] != "..")
                        segments.RemoveAt(segments.Count - 1);
                    else
                        segments.Add(segment);
                    continue;
                }
                segments.Add(segment);
            }

            string joined = string.Join("/", segments);
            if (prefix == "/")
                return "/" + joined;
            return prefix.Length > 0 ? prefix + "/" + joined : joined;
        }

        private sealed class Resolution
        {
            private readonly Func<string, string> _load;
            private readonly ICollection<string> _files;
            private readonly Dictionary<string, IReadOnlyList<string>> _sources =
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            private readonly Dictionary<string, FunctionDefinition> _functions =
                new Dictionary<string, FunctionDefinition>(StringComparer.Ordinal);
            // Unity's asset paths are case-insensitive on Windows and macOS, so two spellings of one
            // file count as the same file for the cycle check and the include-once rule.
            private readonly HashSet<string> _included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<IncludeStatement> _includes = new List<IncludeStatement>();
            private readonly List<string> _stack = new List<string>();

            public Resolution(Func<string, string> load, ICollection<string> files)
            {
                _load = load;
                _files = files;
            }

            public ResolvedScript Run(string entrySource, string entryFile)
            {
                ParsedScript entry = new DslParser().Parse(entrySource, entryFile);
                _sources[entryFile ?? string.Empty] = SplitLines(entrySource);
                _files.Add(entryFile);
                if (!string.IsNullOrEmpty(entryFile))
                    _stack.Add(entryFile);

                AddFunctions(entry.Functions);
                _includes.AddRange(entry.Includes);

                List<Statement> statements = Merge(entry.Statements, entryFile);
                return new ResolvedScript(new ParsedScript(statements, _functions, _includes), _files, _sources);
            }

            private List<Statement> Merge(IReadOnlyList<Statement> statements, string file)
            {
                var merged = new List<Statement>(statements.Count);
                foreach (Statement statement in statements)
                {
                    if (statement is IncludeStatement include)
                    {
                        merged.AddRange(MergeInclude(include, file));
                        continue;
                    }
                    merged.Add(statement);
                }
                return merged;
            }

            private List<Statement> MergeInclude(IncludeStatement include, string fromFile)
            {
                string path = ResolvePath(fromFile, include.Path);

                int onStack = IndexOnStack(path);
                if (onStack >= 0)
                    throw new ParseException(include.Source, $"Include cycle: {Chain(path)}.");
                if (_included.Contains(path))
                    return NoStatements;   // included once: a diamond adds the file's commands only once

                if (_load == null)
                    throw new ParseException(include.Source,
                        $"'include \"{include.Path}\"' needs a file loader; use ScriptCompiler.CompileWithIncludes.");

                string source;
                try
                {
                    source = _load(path);
                }
                catch (Exception e) when (e is not ParseException)
                {
                    throw new ParseException(include.Source, $"Cannot include '{include.Path}': {e.Message}");
                }
                if (source == null)
                    throw new ParseException(include.Source, $"Cannot include '{include.Path}': no source was loaded.");

                _included.Add(path);
                _files.Add(path);
                _stack.Add(path);
                try
                {
                    ParsedScript parsed = new DslParser().Parse(source, path);
                    _sources[path] = SplitLines(source);
                    AddFunctions(parsed.Functions);
                    _includes.AddRange(parsed.Includes);
                    return Merge(parsed.Statements, path);
                }
                finally
                {
                    _stack.RemoveAt(_stack.Count - 1);
                }
            }

            private int IndexOnStack(string path)
            {
                for (int i = 0; i < _stack.Count; i++)
                {
                    if (string.Equals(_stack[i], path, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
                return -1;
            }

            private string Chain(string path)
            {
                var chain = new List<string>(_stack.Count + 1);
                foreach (string file in _stack)
                    chain.Add(file);
                chain.Add(path);
                return string.Join(" -> ", chain);
            }

            private void AddFunctions(IReadOnlyDictionary<string, FunctionDefinition> functions)
            {
                foreach (KeyValuePair<string, FunctionDefinition> function in functions)
                {
                    if (_functions.ContainsKey(function.Key))
                        throw new ParseException(function.Value.Source, $"Duplicate function '{function.Key}'.");
                    _functions.Add(function.Key, function.Value);
                }
            }

            private static IReadOnlyList<string> SplitLines(string source) =>
                source.Replace("\r\n", "\n").Split('\n');
        }
    }
}
