using System;
using System.Collections.Generic;
using System.Linq;
using NovelForge.Runtime;
using UnityEditor;
using UnityEngine;

namespace NovelForge.Editor
{
    // The table of variables shared by both modes of the Story Debugger: a field by type for every name, and a row that
    // adds a new one in literal syntax.
    internal sealed class VariableTableGUI
    {
        internal readonly struct Row
        {
            public Row(string name, Type type, object value, bool isSet)
            {
                Name = name;
                Type = type;
                Value = value;
                IsSet = isSet;
            }

            public string Name { get; }
            public Type Type { get; }
            public object Value { get; }
            public bool IsSet { get; }
        }

        private string _newName = string.Empty;
        private string _newValue = string.Empty;
        private string _newError;

        // Names the script knows, in its order, then the others by name. Numbers read from JSON show as int and float.
        internal static IReadOnlyList<Row> Rows(IReadOnlyList<(string Name, Type Type)> known, IReadOnlyDictionary<string, object> values)
        {
            var rows = new List<Row>();
            var listed = new HashSet<string>();
            foreach (var (name, type) in known)
            {
                listed.Add(name);
                rows.Add(values.TryGetValue(name, out object value) ? SetRow(name, value) : new Row(name, type, null, false));
            }
            foreach (var pair in values.Where(p => !listed.Contains(p.Key)).OrderBy(p => p.Key, StringComparer.Ordinal))
                rows.Add(SetRow(pair.Key, pair.Value));
            return rows;
        }

        private static Row SetRow(string name, object value)
        {
            object shown = Normalize(value);
            return new Row(name, shown?.GetType() ?? typeof(string), shown, true);
        }

        private static object Normalize(object value) => value switch
        {
            long l => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
            double d => (float)d,
            _ => value,
        };

        // A name the script grammar accepts and a value in the script's literal syntax.
        internal static bool TryParseNew(string name, string literal, out object value, out string error)
        {
            value = null;
            error = null;
            var match = DslLinePatterns.SetLine.Match($"set {name} = 0");
            if (!match.Success || match.Groups[1].Value != name)
            {
                error = $"'{name}' is not a variable name.";
                return false;
            }
            if (!NovelForge.Runtime.ScriptCompiler.TryParseLiteral((literal ?? string.Empty).Trim(), out value))
            {
                error = "The value must be true, false, a number or a \"quoted string\".";
                return false;
            }
            return true;
        }

        public void Draw(IReadOnlyList<(string Name, Type Type)> known, IReadOnlyDictionary<string, object> values, Action<string, object> onChange)
        {
            foreach (Row row in Rows(known, values))
                DrawRow(row, onChange);
            DrawAddRow(onChange);
        }

        // Delayed fields: the value applies on Enter or losing focus, so the window's refresh cannot disturb typing.
        private static void DrawRow(Row row, Action<string, object> onChange)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Color content = GUI.contentColor;
                if (!row.IsSet)
                    GUI.contentColor = Color.gray;
                string label = row.IsSet ? row.Name : $"{row.Name} (not set)";
                EditorGUI.BeginChangeCheck();
                object edited = row.Type == typeof(bool) ? EditorGUILayout.Toggle(label, row.Value is true)
                    : row.Type == typeof(int) ? EditorGUILayout.DelayedIntField(label, row.Value is int i ? i : 0)
                    : row.Type == typeof(float) ? EditorGUILayout.DelayedFloatField(label, row.Value is float f ? f : 0f)
                    : (object)EditorGUILayout.DelayedTextField(label, row.Value?.ToString() ?? string.Empty);
                if (EditorGUI.EndChangeCheck())
                    onChange(row.Name, edited);
                GUI.contentColor = content;
            }
        }

        private void DrawAddRow(Action<string, object> onChange)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _newName = EditorGUILayout.TextField(_newName, GUILayout.MinWidth(80));
                _newValue = EditorGUILayout.TextField(_newValue, GUILayout.MinWidth(80));
                if (GUILayout.Button("Add", GUILayout.Width(50)))
                {
                    if (TryParseNew(_newName, _newValue, out object value, out _newError))
                    {
                        onChange(_newName, value);
                        _newName = string.Empty;
                        _newValue = string.Empty;
                        GUI.FocusControl(null);
                    }
                    // A new row or message changes the controls: this event must not go on past them.
                    GUIUtility.ExitGUI();
                }
            }
            if (_newError != null)
                EditorGUILayout.HelpBox(_newError, MessageType.Warning);
        }
    }
}
