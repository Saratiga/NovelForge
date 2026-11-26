# Полноценный язык выразительности DSL — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use the `subagent-driven-development` skill (recommended) or the `executing-plans` skill to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Дать `.nfscript` полноценный язык выразительности — выражения, значения (число/строка/bool/null/массив/словарь), булевы условия, присваивание в выражение, циклы, функции с параметрами/локальными/возвратом, `gosub` с параметрами, интерполяцию `{expr}`, `choice if`, `include`, и эргономику парсера — на едином лексере/парсере для рантайма и редактора, без ломки скриптов и сейвов 0.9.0.

**Architecture:** Самописный front-end (`DslLexer` → `DslParser` рекурсивный спуск + Pratt → AST), общий для рантайма и редактора. Рантайм оценивает выражения AST интерпретатором, командная модель `Command`-списка и корутинный `PlaybackController` сохраняются. Два механизма подпрограмм: `function … endfunction` (чистая, синхронная, возврат значения) и `gosub label(args)` + `params`/`local` (переиспользуемая сцена, может показывать реплики).

**Tech Stack:** C# (Unity 6000.6, .NET Standard 2.1), Newtonsoft.Json (уже зависимость), Unity Test Framework (NUnit, EditMode/PlayMode), без новых пакетов.

**Spec:** [docs/superpowers/specs/2026-11-26-dsl-language-design.md](../specs/2026-11-26-dsl-language-design.md) — план аргументирует из спеки; исполнитель читает оба документа.

## Global Constraints

- **Test command** (абсолютные пути, без `-quit`; запускать и **синхронно поллить** свежий `TestResults.xml` каждые 20–30 с до ~90 с; если «Couldn't set project path» — создать `TestProject~\Assets` через `New-Item -ItemType Directory -Force`; если `ILPPTrigger: Can't find file \\.\pipe\...` — просто повторить команду один раз):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe" -batchmode -projectPath "<worktree-root>\TestProject~" -runTests -testPlatform EditMode -testResults "<worktree-root>\TestProject~\TestResults.xml" -logFile "<worktree-root>\TestProject~\Logs\RunTests.log"
```

После прогона читать `TestProject~\TestResults.xml`: корень `<test-run>` должен иметь `failed="0"` и `passed` = ожидаемое число (ниже по задачам — «baseline + N»).
- **PlayMode test command** — та же строка, но `-testPlatform PlayMode`.
- **`.meta` файлы только генерирует Unity** (прогоном тестов, который импортирует проект). Никогда не писать `.meta` руками. Каждый `git add` — всей содержащей папки (`git add Runtime/Parsing Tests/Runtime/...`), не отдельных файлов.
- **Работа в git worktree**: создать через `using-git-worktrees`; корень worktree получать через `git rev-parse --show-toplevel`, все пути к `-testResults`/`-logFile` строить от него абсолютно (относительный `TestProject~` Unity дублирует в `TestProject~\TestProject~\...`).
- **Корутины в EditMode** прогонять через существующий `CoroutineTestUtil.RunToCompletion` (рекурсивно дренит вложенные `IEnumerator`), не через `StartCoroutine` — как все существующие тесты команд.
- **Ошибки**: ошибки компиляции — `ParseException` с `(файл, строка)`; ошибки выполнения — `Debug.LogError` с источником + конец прогона (исключение не вылетает); никакого «молчаливого съедания» текста.
- **Числа — `double`** (единый числовой тип); неявных дефолтов `0/false/""` для отсутствующих переменных больше нет (чтение → `null`).
- **Существующие скрипты/сейвы 0.9.0 работают**: супермножество, кроме трёх осознанных правок (§6–7 спеки: `return` вне `function`/`gosub` — ошибка; эмоция/позиция — только хвостовой токен; `//` после пробела — комментарий).
- **Baseline**: перед первым заданием прогнать полный EditMode suite и записать число прошедших тестов как `baseline`; каждая задача отчитывается `baseline + N` (или −M при удалении/замене тестов).

---

## File Structure (все новые/изменённые файлы)

### Новые (Runtime — `Runtime/Parsing/` и `Runtime/Values/`)

- `Runtime/Values/ScriptValue.cs` — `ValueOps` (приведение/арифметика/сравнение/`str`) + `ValueFormat` числа.
- `Runtime/Values/ScriptValueConverter.cs` — Newtonsoft-конвертер `object` ↔ `double/bool/string/List<object>/Dictionary<string,object>`.
- `Runtime/Parsing/DslToken.cs` — перечисления токенов и структура `Token { Kind, Text, Line, Column, File }`.
- `Runtime/Parsing/DslLexer.cs` — лексер (комментарии, экраны, строки, числа, `{…}`).
- `Runtime/Parsing/Expressions.cs` — `IExpression` + узлы выражений (см. Task 3).
- `Runtime/Parsing/ExpressionParser.cs` — Pratt-парсер выражений.
- `Runtime/Parsing/Statements.cs` — AST операторов (см. Task 5).
- `Runtime/Parsing/DslParser.cs` — парсер исходника → `ParsedScript`.
- `Runtime/Parsing/SourceRef.cs` — `(File, Line, Column)` + `ParseException`.
- `Runtime/Parsing/TextTemplate.cs` — сегменты интерполяции для текста реплик.
- `Runtime/Values/EvalContext.cs` — контекст вычислений (глобалы + стек фреймов + вызов функций).
- `Runtime/Values/BuiltinFunctions.cs` — статический реестр встроенных функций.
- `Runtime/Commands/ScriptScopeStack.cs` — стек локальных фреймов (для `gosub`).
- `Runtime/Commands/FunctionDefinition.cs` — определение функции (не `Command`).
- `Runtime/Commands/ScriptFunctionEvaluator.cs` — синхронный интерпретатор чистых операторов.
- `Runtime/Commands/Builtin/WhileCommand.cs`, `ForEachCommand.cs`, `BreakCommand.cs`, `ContinueCommand.cs`, `CallFunctionCommand.cs`.

### Изменённые (Runtime)

- `Runtime/Commands/VariableStore.cs` — типизированные значения, `GetNumber`, убраны дефолты; оставлены `GetInt/GetFloat/GetBool/GetString` как совместимые помощники.
- `Runtime/Parsing/ScriptCompiler.cs` — потребляет `DslParser`, понижает операторы в команды.
- `Runtime/Parsing/DslGrammar.cs` — оставить только лексику (`Identifier`, метки, `end`, `@id`); regex логики (`SetLine`/`IfLine`/`DialogueLine`/…) уходят.
- `Runtime/Commands/Builtin/SetVariableCommand.cs` — RHS `IExpression`, lvalue, ops.
- `Runtime/Commands/Builtin/ConditionalJumpCommand.cs` — условие `IExpression`.
- `Runtime/Commands/Builtin/ChoiceCommand.cs` — условие на вариант + `TextTemplate`.
- `Runtime/Commands/Builtin/SayLineCommand.cs` — `TextTemplate` + интерполяция.
- `Runtime/Commands/Builtin/GosubCommand.cs` — аргументы + фрейм.
- `Runtime/Commands/Builtin/ReturnCommand.cs` — снятие фрейма; вне функции/метки — ошибка компиляции.
- `Runtime/Commands/StoryPointer.cs` + `IStoryPointer.cs` — без изменений публичного интерфейса (фреймы живут в `ScriptScopeStack`/`StoryContext`).
- `Runtime/Commands/StoryContext.cs` — добавить `ScopeStack`.
- `Runtime/Commands/PlaybackController.cs` — прокинуть `ScopeStack` в снапшот.
- `Runtime/SaveLoad/SaveData.cs`, `PlaybackSnapshot.cs`, `JsonSaveStorage.cs`, `SaveLoadController.cs` — v3, фреймы с локалями, конвертер.

### Новые/изменённые (Editor)

- `Editor/GraphDocumentParser.cs` — перевести на `DslParser`.
- `Editor/DslSyntaxHighlighter.cs`, `Editor/DslAutocompleteProvider.cs`, `Editor/ScriptVariables.cs`, `Editor/Checks/ScriptLineChecks.cs`, `Editor/Checks/ScriptChecker.cs`, `Editor/Checks/StoryWalker.cs`, `Editor/Checks/ScriptDraftExporter.cs` — новые синтаксисы.
- `Editor/NovelScriptImporter.cs`, `Editor/NovelCommandDependency.cs` — зависимости `include`.

### Тесты (новые)

`Tests/Runtime/Values/ScriptValueTests.cs`, `ScriptValueConverterTests.cs`, `DslLexerTests.cs`, `ExpressionParserTests.cs`, `ExpressionEvaluatorTests.cs`, `DslParserTests.cs`, `ScriptCompilerExpressionTests.cs`, `FunctionEvaluatorTests.cs`, `GosubScopeTests.cs`, `IncludeTests.cs`, `SaveV3MigrationTests.cs`; `Tests/PlayMode/DslExpressionPlayModeTests.cs`; `Tests/Editor/GraphDocumentParserExpressionTests.cs`, `DslSyntaxHighlighterExpressionTests.cs`, `ScriptVariablesExpressionTests.cs`, `ScriptLineChecksExpressionTests.cs`, `StoryWalkerExpressionTests.cs`.

---

## Порядок и параллелизм

Критический путь (последовательно): **1 → 2 → 3 → 4 → 5 → 6 → 8 → 10**.
Параллельно можно: **7** (после 4+5) ∥ 6; **9** (после 6) ∥ 7,8; **11, 12, 13, 14** (после 5+6) — параллельно друг другу; **15** — последним.

| Task | Зависит от | Параллельно с |
|---|---|---|
| 1 Values | — | — |
| 2 Lexer | — | 1 |
| 3 Expr AST+parser | 2 | — |
| 4 Evaluator | 1, 3 | — |
| 5 Statements + DslParser | 2, 3 | — |
| 6 Compiler lowering | 4, 5 | 7 |
| 7 Functions | 4, 5 | 6 |
| 8 gosub scope | 6 | 9 |
| 9 include | 6 | 7, 8 |
| 10 Save v3 | 1, 8 | 11–14 |
| 11–14 Editor | 5, 6 (9 для графа) | друг с другом |
| 15 Polish | все | — |

---

## Task 1: Модель значений, `ValueOps`, конвертер сейвов

**Files:**
- Create: `Runtime/Values/ScriptValue.cs`
- Create: `Runtime/Values/ScriptValueConverter.cs`
- Test: `Tests/Runtime/Values/ScriptValueTests.cs`
- Test: `Tests/Runtime/Values/ScriptValueConverterTests.cs`

**Interfaces:**
- Produces (используют Task 4, 6, 8, 10 и все editor-таски):
  - `public static class ValueOps` — статические методы `Add`, `Subtract`, `Multiply`, `Divide`, `Modulo`, `Negate`, `Not`, `And`, `Or`, `Equal`, `NotEqual`, `Less`, `LessOrEqual`, `Greater`, `GreaterOrEqual`, `IsTruthy(bool)`, `ToString(object)` — все принимают/возвращают `object` и бросают `EvaluationException` (новый тип, см. ниже) с осмысленным сообщением.
  - `public static double AsNumber(object value)` — бросает `EvaluationException`, если значение не `double`.
  - `public static string ValueToString(object value)` — формат: `double` без `.0` (2 → «2», 2.5 → «2.5»), `bool` → «true»/«false», `null` → «», список/словарь — компактная запись через конвертер ниже.
  - `public sealed class EvaluationException : Exception` — `SourceRef Source` (пока null; Task 4 заполнит) + `Message`.
  - `public class ScriptValueConverter : JsonConverter` — сериализует/десериализует `object`-значения: `JObject`→`Dictionary<string,object>`, `JArray`→`List<object>`, целое число (`long`/`int`/`BigInteger`)→`double`, дробное→`double`.

- [ ] **Step 1: Написать падающий тест**

`Tests/Runtime/Values/ScriptValueTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class ScriptValueTests
{
    [Test]
    public void Add_NumberPlusNumber_Adds() =>
        Assert.That(ValueOps.Add(2d, 3d), Is.EqualTo(5d));

    [Test]
    public void Add_StringPlusString_Concatenates() =>
        Assert.That(ValueOps.Add("ab", "cd"), Is.EqualTo("abcd"));

    [Test]
    public void Add_ListPlusList_Concatenates()
    {
        var list = ValueOps.Add(new System.Collections.Generic.List<object> { 1d }, new System.Collections.Generic.List<object> { 2d });
        Assert.That(list, Is.EquivalentTo(new System.Collections.Generic.List<object> { 1d, 2d }));
    }

    [Test]
    public void Add_NumberPlusString_Throws() =>
        Assert.Throws<EvaluationException>(() => ValueOps.Add(1d, "x"));

    [Test]
    public void Divide_ByZero_Throws() =>
        Assert.Throws<EvaluationException>(() => ValueOps.Divide(1d, 0d));

    [Test]
    public void Equal_NumberVsString_IsFalse() =>
        Assert.That(ValueOps.Equal(1d, "1"), Is.False);

    [Test]
    public void ValueToString_WholeDouble_HasNoDot() =>
        Assert.That(ValueOps.ValueToString(2d), Is.EqualTo("2"));

    [Test]
    public void ValueToString_Half_HasDot() =>
        Assert.That(ValueOps.ValueToString(2.5d), Is.EqualTo("2.5"));
}
```

`Tests/Runtime/Values/ScriptValueConverterTests.cs`:

```csharp
using NUnit.Framework;
using Newtonsoft.Json;
using NovelForge.Runtime;
using System.Collections.Generic;

public class ScriptValueConverterTests
{
    [Test]
    public void RoundTrip_List_BecomesListNotJArray()
    {
        var store = new Dictionary<string, object> { ["x"] = new List<object> { 1d, 2d } };
        var settings = new JsonSerializerSettings { Converters = { new ScriptValueConverter() } };
        string json = JsonConvert.SerializeObject(store, settings);
        var back = JsonConvert.DeserializeObject<Dictionary<string, object>>(json, settings);
        Assert.That(back["x"], Is.InstanceOf<List<object>>());
        Assert.That(back["x"], Is.EquivalentTo(new List<object> { 1d, 2d }));
    }

    [Test]
    public void RoundTrip_Map_BecomesDictionaryNotJObject()
    {
        var store = new Dictionary<string, object> { ["x"] = new Dictionary<string, object> { ["k"] = 1d } };
        var settings = new JsonSerializerSettings { Converters = { new ScriptValueConverter() } };
        string json = JsonConvert.SerializeObject(store, settings);
        var back = JsonConvert.DeserializeObject<Dictionary<string, object>>(json, settings);
        Assert.That(back["x"], Is.InstanceOf<Dictionary<string, object>>());
    }
}
```

- [ ] **Step 2: Запустить тесты — убедиться, что падают**

Запустить EditMode-команду. Expected: compile error — `ValueOps`/`ScriptValueConverter`/`EvaluationException` не существуют.

- [ ] **Step 3: Реализовать минимально**

`Runtime/Values/ScriptValue.cs` (каркас; `ValueOps` реализует семантику из спеки §3.1):

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NovelForge.Runtime
{
    public sealed class EvaluationException : Exception
    {
        public SourceRef Source { get; internal set; }
        public EvaluationException(string message) : base(message) { }
    }

    public static class ValueOps
    {
        public static double AsNumber(object value)
        {
            if (value is double d) return d;
            throw new EvaluationException($"Expected a number, got {TypeName(value)}.");
        }

        public static object Add(object l, object r) { /* число+число, строка+строка, список+список; иначе throw */ }
        public static object Subtract(object l, object r) => AsNumber(l) - AsNumber(r);
        public static object Multiply(object l, object r) => AsNumber(l) * AsNumber(r);
        public static object Divide(object l, object r) { double d = AsNumber(r); if (d == 0) throw new EvaluationException("Division by zero."); return AsNumber(l) / d; }
        public static object Modulo(object l, object r) { double d = AsNumber(r); if (d == 0) throw new EvaluationException("Modulo by zero."); return AsNumber(l) % d; }
        public static object Negate(object v) => -AsNumber(v);
        public static object Not(object v) => !AsBool(v);
        public static object And(object l, object r) => AsBool(l) && AsBool(r);
        public static object Or(object l, object r) => AsBool(l) || AsBool(r);
        // Equal/NotEqual/Less/... : спека §3.1 (null-правила, однотипные сравнения, строки по ординалу)
        public static string ValueToString(object value) { /* спека §3.7 */ }
        public static bool AsBool(object v) { if (v is bool b) return b; throw new EvaluationException("Expected a bool."); }
        private static string TypeName(object v) => v == null ? "null" : v.GetType().Name;
    }
}
```

`Runtime/Values/ScriptValueConverter.cs` — `JsonConverter` (переопределить `CanConvert`, `ReadJson`, `WriteJson`; в `ReadJson` различать `JObject`/`JArray`/`JValue`; целые приводить к `double`).

- [ ] **Step 4: Запустить тесты — убедиться, что проходят**

Expected: `failed="0"`, 10 новых тестов (baseline + 10).

- [ ] **Step 5: Commit**

```powershell
git add Runtime/Values Tests/Runtime/Values
git commit -m "feat: script value model, ValueOps and save value converter"
```

---

## Task 2: Лексер

**Files:**
- Create: `Runtime/Parsing/DslToken.cs`
- Create: `Runtime/Parsing/DslLexer.cs`
- Test: `Tests/Runtime/DslLexerTests.cs`

**Interfaces:**
- Consumes: `SourceRef` (см. Task 5 — здесь достаточно поля `File`/`Line` в `Token`).
- Produces (Task 3, 5):
  - `enum TokenKind { Eof, Newline, Identifier, Number, String, Symbol, InterpolationStart, InterpolationEnd }`
  - `struct Token { TokenKind Kind; string Text; int Line; int Column; }`
  - `public class DslLexer { public DslLexer(string source, string file = null); public List<Token> Tokenize(); }`
  - Правила: `//` после пробела/начала строки — комментарий до конца строки; `{` внутри текста реплики/нарратива/выбора открывает интерполяцию до `}`; строки `"…"` с экранами `\" \\ \n \t`; числа `123`, `1.5`, `.5`, `1e3`; экраны `\# \@ \{ \left \right \center` — выдавать как `Identifier`/`Symbol` с пометкой «экранирован» (поле в токене или спец. `TokenKind.Escaped`); идентификатор `[A-Za-z_][A-Za-z0-9_]*`; символы `( ) [ ] { } , : = == != < <= > >= + - * / % . ->`.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/DslLexerTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;
using System.Linq;

public class DslLexerTests
{
    private static string[] Texts(System.Collections.Generic.List<Token> tokens) =>
        tokens.Where(t => t.Kind != TokenKind.Eof && t.Kind != TokenKind.Newline).Select(t => t.Text).ToArray();

    [Test]
    public void InlineComment_AfterSpace_IsDropped() =>
        Assert.That(Texts(new DslLexer("set x = 1 // note").Tokenize()),
            Is.EqualTo(new[] { "set", "x", "=", "1" }));

    [Test]
    public void Url_DoubleSlash_IsNotComment() =>
        Assert.That(Texts(new DslLexer("> see https://x.io").Tokenize()),
            Is.EqualTo(new[] { ">", "see", "https://x.io" }));

    [Test]
    public void Interpolation_BracePair_IsSplit() =>
        Assert.That(new DslLexer("> Hi {name}!").Tokenize().Any(t => t.Kind == TokenKind.InterpolationStart), Is.True);

    [Test]
    public void Number_Exponent_Lexes() =>
        Assert.That(Texts(new DslLexer("set x = 1e3").Tokenize()), Is.EqualTo(new[] { "set", "x", "=", "1e3" }));

    [Test]
    public void EscapedHash_IsText() =>
        Assert.That(Texts(new DslLexer("> call \\#42").Tokenize()), Is.EqualTo(new[] { ">", "call", "\\#42" }));

    [Test]
    public void String_Escapes_AreKept() =>
        Assert.That(new DslLexer("\"a\\\"b\"").Tokenize().First(t => t.Kind == TokenKind.String).Text, Is.EqualTo("\"a\\\"b\""));
}
```

- [ ] **Step 2: Запустить — падает** (compile error, `DslLexer` не существует).
- [ ] **Step 3: Реализовать** `DslLexer` по правилам выше. Инлайн-комментарий: `//` считается комментарием только если предыдущий символ — пробел/таб или начало строки.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +6 тестов).
- [ ] **Step 5: Commit** `git add Runtime/Parsing Tests/Runtime` → `feat: DSL lexer with comments, escapes and interpolation markers`.

---

## Task 3: AST выражений + Pratt-парсер

**Files:**
- Create: `Runtime/Parsing/Expressions.cs`
- Create: `Runtime/Parsing/ExpressionParser.cs`
- Test: `Tests/Runtime/ExpressionParserTests.cs`

**Interfaces:**
- Consumes: `Token`/`TokenKind` (Task 2), `EvaluationException` (Task 1).
- Produces (Task 4, 5, 6, 7):
  - `public interface IExpression { object Evaluate(EvalContext ctx); }` (EvalContext — Task 4; здесь объявить как forward-тип, или объявить `EvalContext` заглушкой уже сейчас — см. Task 4).
  - Узлы (все реализуют `IExpression`): `LiteralExpression(object value)`, `VariableExpression(string name)`, `UnaryExpression(UnaryOp op, IExpression operand)`, `BinaryExpression(BinaryOp op, IExpression l, IExpression r)`, `IndexExpression(IExpression target, IExpression index)`, `MemberExpression(IExpression target, string member)`, `CallExpression(string name, IReadOnlyList<IExpression> args, object target)`, `ListLiteralExpression(IReadOnlyList<IExpression> items)`, `MapLiteralExpression(IReadOnlyList<(string key, IExpression value)> entries)`.
  - `enum UnaryOp { Negate, Not }`, `enum BinaryOp { Add, Subtract, Multiply, Divide, Modulo, Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual, And, Or }`.
  - `public class ExpressionParser { public IExpression Parse(List<Token> tokens); }` — Pratt (precedence climbing) с приоритетами из спеки §3.3.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/ExpressionParserTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;
using System.Collections.Generic;
using System.Linq;

public class ExpressionParserTests
{
    private static IExpression Parse(string src) => new ExpressionParser().Parse(new DslLexer(src).Tokenize());

    [Test]
    public void Precedence_MultiplyBeforeAdd()
    {
        var expr = (BinaryExpression)Parse("1 + 2 * 3");
        Assert.That(expr.Op, Is.EqualTo(BinaryOp.Add));
        Assert.That(((BinaryExpression)expr.Right).Op, Is.EqualTo(BinaryOp.Multiply));
    }

    [Test]
    public void And_BindsLowerThanComparison()
    {
        var expr = (BinaryExpression)Parse("a > 1 and b < 2");
        Assert.That(expr.Op, Is.EqualTo(BinaryOp.And));
    }

    [Test]
    public void Unary_Not_OfComparison()
    {
        var expr = (UnaryExpression)Parse("not a == 1");
        Assert.That(expr.Op, Is.EqualTo(UnaryOp.Not));
        Assert.That(expr.Operand, Is.InstanceOf<BinaryExpression>());
    }

    [Test]
    public void IndexAndMember()
    {
        var expr = (IndexExpression)Parse("list[0]");
        Assert.That(expr.Target, Is.InstanceOf<VariableExpression>());
    }

    [Test]
    public void Call_WithArgs()
    {
        var expr = (CallExpression)Parse("score(1, x)");
        Assert.That(expr.Name, Is.EqualTo("score"));
        Assert.That(expr.Args.Count, Is.EqualTo(2));
    }

    [Test]
    public void MapLiteral_Parses()
    {
        var expr = (MapLiteralExpression)Parse("{a: 1, \"b\": 2}");
        Assert.That(expr.Entries.Count, Is.EqualTo(2));
    }
}
```

- [ ] **Step 2: Запустить — падает** (compile error).
- [ ] **Step 3: Реализовать** `IExpression` + узлы (метод `Evaluate` пока `throw new NotImplementedException()` или оставить абстрактным — Task 4 заполнит; чтобы компилировалось, узлы могут реализовать `Evaluate` через `ValueOps` уже сейчас — допустимо), и `ExpressionParser` (Pratt). Парсер принимает список токенов лексера, пропускает `Newline`/`Eof`, парсит primary → postfix (индекс/точка/вызов) → unary → бинарные по приоритету.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +6 тестов).
- [ ] **Step 5: Commit** → `feat: expression AST and Pratt parser`.

---

## Task 4: Вычислитель выражений + встроенные функции + `EvalContext`

**Files:**
- Create: `Runtime/Values/EvalContext.cs`
- Create: `Runtime/Values/BuiltinFunctions.cs`
- Create: `Runtime/Commands/ScriptScopeStack.cs` (минимальная версия: `Push/Pop/TryGet/Declare/Set`; Task 8 доводит до полной)
- Modify: `Runtime/Commands/VariableStore.cs`
- Test: `Tests/Runtime/Values/ExpressionEvaluatorTests.cs`

**Interfaces:**
- Consumes: `IExpression`/узлы (Task 3), `ValueOps`/`EvaluationException` (Task 1).
- Produces (Task 5, 6, 7, 8):
  - `public class EvalContext { public VariableStore Globals { get; } public ScriptScopeStack Scopes { get; } public object GetVariable(string name); public void SetVariable(string name, object value); }` — чтение: верхний фрейм `Scopes`, затем глобалы; запись: если имя есть в верхнем фрейме (объявлено `local`/`params`) — во фрейм, иначе в глобалы. `ScriptScopeStack` из Task 8; в этом таске — минимальная версия (пустой стек, операции `Push/Pop/TryGet/Declare/Set`).
  - `public static class BuiltinFunctions { public static bool TryInvoke(string name, object[] args, out object result); }` — `random`, `randomf`, `len`, `abs`, `min`, `max`, `floor`, `ceil`, `round`, `int`, `float`, `str`, `bool`, `has`, `get` (семантика из спеки §3.3).
  - `VariableStore`: убрать неявные дефолты в `GetInt/GetFloat/GetBool/GetString` не нужно (это breaking — но спека §4.2 требует `null` для отсутствующих через `EvalContext`; `VariableStore`-помощники остаются как совместимые с прежними дефолтами). Добавить `public double GetNumber(string name)` (бросает `EvaluationException`, если отсутствует/не число) и `public void Set(string name, object value)` (без изменений).

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/Values/ExpressionEvaluatorTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class ExpressionEvaluatorTests
{
    private static object Eval(string src, VariableStore vars = null)
    {
        var globals = vars ?? new VariableStore();
        return new ExpressionParser().Parse(new DslLexer(src).Tokenize())
            .Evaluate(new EvalContext(globals, new ScriptScopeStack()));
    }

    [Test]
    public void Arithmetic_Evaluates() => Assert.That(Eval("1 + 2 * 3"), Is.EqualTo(7d));

    [Test]
    public void And_ShortCircuits_DoesNotThrowOnRight() =>
        Assert.That(Eval("false and (1 / 0 > 0)"), Is.EqualTo(false));

    [Test]
    public void Variable_ReadsFromStore()
    {
        var v = new VariableStore(); v.Set("x", 5d);
        Assert.That(Eval("x * 2", v), Is.EqualTo(10d));
    }

    [Test]
    public void UndefinedVariable_IsNull() => Assert.That(Eval("nope"), Is.Null);

    [Test]
    public void Index_OnList()
    {
        var v = new VariableStore(); v.Set("list", new System.Collections.Generic.List<object> { 10d, 20d });
        Assert.That(Eval("list[1]", v), Is.EqualTo(20d));
    }

    [Test]
    public void Builtin_Random_InRange()
    {
        for (int i = 0; i < 100; i++)
        {
            double r = (double)Eval("random(1, 6)");
            Assert.That(r, Is.InRange(1, 6));
            Assert.That(r % 1, Is.EqualTo(0));
        }
    }

    [Test]
    public void Builtin_Len_OfString() => Assert.That(Eval("len(\"abc\")"), Is.EqualTo(3d));

    [Test]
    public void RuntimeError_SetsSource()
    {
        var ex = Assert.Throws<EvaluationException>(() => Eval("1 / 0"));
        Assert.That(ex.Message, Does.Contain("zero"));
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** `EvalContext`, `ScriptScopeStack` (минимальный), `BuiltinFunctions`, и заполнить `Evaluate` всех узлов выражений (Task 3). `and`/`or` — короткое замыкание (в `BinaryExpression.Evaluate` для `And`/`Or` вычислять правый операнд только при необходимости). `CallExpression`: сначала `BuiltinFunctions.TryInvoke`, затем пользовательские функции (target из Task 7 — пока `null` → throw «Unknown function 'x'»). Ошибки — `EvaluationException`.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +7 тестов).
- [ ] **Step 5: Commit** → `feat: expression evaluator, EvalContext and built-in functions`.

---

## Task 5: AST операторов + `DslParser` → `ParsedScript`

**Files:**
- Create: `Runtime/Parsing/Statements.cs`
- Create: `Runtime/Parsing/DslParser.cs`
- Create: `Runtime/Parsing/SourceRef.cs`
- Create: `Runtime/Parsing/TextTemplate.cs`
- Test: `Tests/Runtime/DslParserTests.cs`

**Interfaces:**
- Consumes: `DslLexer` (Task 2), `ExpressionParser` (Task 3).
- Produces (Task 6, 7, 9, 11–14):
  - `public readonly struct SourceRef { public string File; public int Line; public int Column; }`
  - `public sealed class ParseException : Exception { public SourceRef Source; public ParseException(SourceRef src, string message); }` (существующий `ParseException(int lineNumber, ...)` сохранить как обёртку).
  - `public abstract class Statement { public SourceRef Source; }` + узлы:
    - `LabelStatement(string name)`
    - `EndStatement(string ending)`
    - `JumpStatement(string label, bool isGosub, IReadOnlyList<IExpression> args)`
    - `ReturnStatement(IExpression value)`
    - `SetStatement(LValue target, AssignOp op, IExpression value)`; `LValue` — имя/индекс/член-цепочка (класс `LValue { string Name; IReadOnlyList<object> Path }` где элемент пути — int-индекс или string-ключ).
    - `IfStatement(IExpression cond, IReadOnlyList<Statement> then, IReadOnlyList<(IExpression, IReadOnlyList<Statement>)> elseIfs, IReadOnlyList<Statement> elseBody)`
    - `WhileStatement(IExpression cond, IReadOnlyList<Statement> body)`
    - `ForStatement(string var, IExpression iterable, IReadOnlyList<Statement> body)`
    - `BreakStatement`, `ContinueStatement`
    - `SayStatement(string characterId, TextTemplate text, string emotion, string position, string lineId)`
    - `ChoiceStatement(IReadOnlyList<ChoiceOptionStatement> options)`; `ChoiceOptionStatement { TextTemplate Text; string LineId; IExpression Condition; string TargetLabel; }`
    - `LocalStatement(IReadOnlyList<string> names)`, `ParamsStatement(IReadOnlyList<string> names)`
    - `ExprStatement(IExpression expr)` (вызов функции ради эффекта)
    - `CommandStatement(string name, string rawArgs)` (generic/кастомные команды)
    - `IncludeStatement(string path)`
  - `public enum AssignOp { Assign, Add, Subtract, Multiply, Divide, Modulo }`
  - `public class TextTemplate { IReadOnlyList<object> Parts; }` — части: `string` (литерал) или `IExpression` (интерполяция). Метод `public string Resolve(EvalContext ctx)` (Task 6/7 используют).
  - `public class ParsedScript { IReadOnlyList<Statement> Statements; IReadOnlyDictionary<string, FunctionDefinition> Functions; IReadOnlyList<IncludeStatement> Includes; }` (FunctionDefinition — Task 7; в этом таске — пустой словарь или заглушка-тип).
  - `public class DslParser { public ParsedScript Parse(string source, string file = null); }` — лексер → операторы с учётом блоков `if/elseif/else/endif`, `while/endwhile`, `for/endfor`, `function/endfunction`, `choice`-вариантов, нарратива/реплик, `set`, `jump`/`gosub`/`return`, `label`, `end`, `local`/`params`, `include`, generic-команд.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/DslParserTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;
using System.Linq;

public class DslParserTests
{
    private static ParsedScript Parse(string s) => new DslParser().Parse(s, "test.nfscript");

    [Test]
    public void IfElseifElse_Parses()
    {
        var stmts = Parse("if a > 1\nset x = 1\nelseif a < 0\nset x = 2\nelse\nset x = 3\nendif").Statements;
        var ifStmt = (IfStatement)stmts[0];
        Assert.That(ifStmt.ElseIfs.Count, Is.EqualTo(1));
        Assert.That(ifStmt.ElseBody.Count, Is.EqualTo(1));
    }

    [Test]
    public void While_Parses() =>
        Assert.That(Parse("while x < 10\nset x = x + 1\nendwhile").Statements[0], Is.InstanceOf<WhileStatement>());

    [Test]
    public void Dialogue_Interpolation_BecomesTemplate()
    {
        var say = (SayStatement)Parse("alice: Hi {name}!").Statements[0];
        Assert.That(say.Text.Parts.Count, Is.EqualTo(3)); // "Hi ", VariableExpression, "!"
    }

    [Test]
    public void Choice_Condition_Parses()
    {
        var choice = (ChoiceStatement)Parse("choice\n\"go\" if flag -> label").Statements[0];
        Assert.That(choice.Options[0].Condition, Is.Not.Null);
        Assert.That(choice.Options[0].TargetLabel, Is.EqualTo("label"));
    }

    [Test]
    public void Return_OutsideFunctionOrGosub_Throws()
    {
        var ex = Assert.Throws<ParseException>(() => Parse("return"));
        Assert.That(ex.Message, Does.Contain("return"));
    }

    [Test]
    public void Gosub_WithArgs_Parses()
    {
        var jump = (JumpStatement)Parse("gosub intro(\"a\", 1)").Statements[0];
        Assert.That(jump.IsGosub, Is.True);
        Assert.That(jump.Args.Count, Is.EqualTo(2));
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** `DslParser` (рекурсивный спуск по токенам, сборка блоков по ключевым словам; `choice` собирает варианты до первой строки, не являющейся вариантом; эмоция/позиция — только хвостовой токен по правилам спеки §3.8; `return` вне функции/gosub-метки — `ParseException`).
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +6 тестов).
- [ ] **Step 5: Commit** → `feat: statement AST and unified DslParser`.

---

## Task 6: Понижение в команды (`ScriptCompiler`) + обновлённые команды

**Files:**
- Modify: `Runtime/Parsing/ScriptCompiler.cs`
- Modify: `Runtime/Parsing/DslGrammar.cs` (удалить regex логики, оставить `Identifier`/`IsIdentifier`/`TryParseLabel`/`TryParseEnd`/`IdTag`/`SpacedIdTag`/`Keywords` — обновлённые)
- Modify: `Runtime/Commands/Builtin/SetVariableCommand.cs`, `ConditionalJumpCommand.cs`, `ChoiceCommand.cs`, `SayLineCommand.cs`
- Create: `Runtime/Commands/Builtin/WhileCommand.cs`, `ForEachCommand.cs`, `BreakCommand.cs`, `ContinueCommand.cs`
- Test: `Tests/Runtime/ScriptCompilerExpressionTests.cs`

**Interfaces:**
- Consumes: `ParsedScript`/`Statement`/`TextTemplate` (Task 5), `EvalContext` (Task 4).
- Produces (Task 8, 9, 10, 11–14, и весь существующий код): `NovelScript` с прежним публичным API (`Commands`, `Labels`, `LineOf`, `SegmentHash`, `ToPosition`, `TryResolve`), но команды теперь держат `IExpression`/`TextTemplate`. Команды ниже — сигнатуры:
  - `SetVariableCommand(LValue target, AssignOp op, IExpression value)` — `Execute` вычисляет `value.Evaluate(ctx)` и пишет в lvalue (элемент/ключ при наличии пути).
  - `ConditionalJumpCommand(IExpression condition, int falseTargetIndex)` — `Execute`: `condition.Evaluate(ctx)` обязано быть `bool` (иначе `EvaluationException` → лог + конец); истина — продолжение, ложь — `pointer.Current = falseTargetIndex`.
  - `ChoiceCommand(IReadOnlyList<TextTemplate> texts, IReadOnlyList<string> ids, IReadOnlyList<IExpression> conditions, int optionCount)` — при показе фильтрует варианты с ложным условием (оценить в текущем `EvalContext`).
  - `SayLineCommand(string characterId, TextTemplate template, string emotion, string position, string lineId)` — `ResolveText(ctx)` через `template.Resolve`.
  - `WhileCommand(IExpression condition, int exitIndex)` — `Execute`: условие истинно → ничего (продолжение в тело); ложно → `pointer.Current = exitIndex`.
  - `ForEachCommand(string varName, IExpression iterable, int exitIndex)` — `Execute`: взять следующий элемент (индекс хранится в команде), присвоить в `ctx.Scopes`/локаль цикла, иначе `pointer.Current = exitIndex`.
  - `BreakCommand(int targetIndex)`, `ContinueCommand(int targetIndex)` — `pointer.Current = targetIndex`.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/ScriptCompilerExpressionTests.cs` (использовать `ScriptCompiler.Compile`, `CoroutineTestUtil.RunToCompletion` для прогона команд на `RecordingDialoguePresenter`-подобных даблах — см. `Tests/Runtime/Doubles/`):

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class ScriptCompilerExpressionTests
{
    private static NovelScript Compile(string s) => new ScriptCompiler().Compile(s);

    [Test]
    public void Set_FromExpression_CompilesToSetVariable()
    {
        var script = Compile("set x = 1 + 2 * 3");
        Assert.That(script.Commands[0], Is.InstanceOf<SetVariableCommand>());
    }

    [Test]
    public void ElseIf_CompilesToConditionalChain()
    {
        var script = Compile("if a > 1\nset x = 1\nelseif a < 0\nset x = 2\nendif");
        Assert.That(script.Commands[0], Is.InstanceOf<ConditionalJumpCommand>());
    }

    [Test]
    public void While_CompilesToWhilePlusBackJump()
    {
        var script = Compile("set i = 0\nwhile i < 3\nset i = i + 1\nendwhile");
        Assert.That(script.Commands[1], Is.InstanceOf<WhileCommand>());
    }

    [Test]
    public void Interpolation_RunsAtRuntime()
    {
        // прогон через CoroutineTestUtil с RecordingDialoguePresenter, переменной name = "Bob",
        // репликой "alice: Hi {name}!" — ожидать, что презентер получил "Hi Bob!"
    }

    [Test]
    public void Choice_If_HidesFalseOption()
    {
        // choice с двумя вариантами, flag=false → презентер получил только один вариант
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** понижение: `ScriptCompiler` больше не regex-парсит, а принимает `ParsedScript` и строит `commands`/`labels`/`pendingLabelRefs`/`blockStack`. Сохранить существующие механизмы: `AllocateId`, `commandLines`/`commandTexts` (для `SegmentHash`), `Attach` (SourceComment). `elseif` — понизить в цепочку `ConditionalJumpCommand` + `JumpCommand` (как `if/else`). `while`/`for` — компилировать с `break`/`continue` через стек циклов. `choice if` — условие в `ChoiceCommand`. Интерполяция — `TextTemplate` в `SayLineCommand`/`ChoiceCommand`. `gosub args` — `GosubCommand` с аргументами (сама привязка — Task 8; здесь `GosubCommand` хранит args и вызывает фрейм-API, который Task 8 доопределит — допускается временный `NotImplementedException` с TODO-меткой, которую Task 8 снимает). Удалить `DslGrammar.SetLine`/`IfLine`/`DialogueLine`/`NarrationLine`/`ChoiceOptionLine` и их использование; обновить `Keywords`.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +5 тестов; существующие compiler-тесты должны остаться зелёными — при расхождении обновить их ожидания, но не ослаблять).
- [ ] **Step 5: Commit** → `feat: lower statement AST to commands; expressions in set/if/choice/say`.

---

## Task 7: Функции (чистые) + `ScriptFunctionEvaluator`

**Files:**
- Create: `Runtime/Commands/FunctionDefinition.cs`
- Create: `Runtime/Commands/ScriptFunctionEvaluator.cs`
- Modify: `Runtime/Parsing/DslParser.cs` (сборка тел `function`, проверка чистоты)
- Modify: `Runtime/Parsing/Statements.cs` (если нужно)
- Test: `Tests/Runtime/FunctionEvaluatorTests.cs`

**Interfaces:**
- Consumes: `Statement` (Task 5), `EvalContext`/`BuiltinFunctions` (Task 4).
- Produces (Task 6 уже ссылается, Task 10 нет): `public sealed class FunctionDefinition { public string Name; public IReadOnlyList<string> Params; public IReadOnlyList<Statement> Body; public SourceRef Source; }`. `public static class ScriptFunctionEvaluator { public static object Evaluate(FunctionDefinition fn, object[] args, EvalContext ctx); }` — свежий фрейм поверх глобалов, выполнить чистые операторы (`Set`/`If`/`While`/`For`/`Break`/`Continue`/`Return`/`ExprStatement`/`Local`), вернуть значение; предел глубины рекурсии 64 (`EvaluationException` при превышении). Чистота: `DslParser` отвергает в теле `function` реплики/нарратив/`bg cg music sfx wait hide fade flash shake`/`choice`/`jump`/`gosub`/`end`/`include`/`CommandStatement` (кастомные) — `ParseException`.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/FunctionEvaluatorTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class FunctionEvaluatorTests
{
    private static FunctionDefinition Def(string body) =>
        new DslParser().Parse("function f(a, b)\n" + body + "\nendfunction", "t").Functions["f"];

    private static object Call(FunctionDefinition fn, params object[] args) =>
        ScriptFunctionEvaluator.Evaluate(fn, args, new EvalContext(new VariableStore(), new ScriptScopeStack()));

    [Test]
    public void Return_ReturnsValue() => Assert.That(Call(Def("return a + b"), 2d, 3d), Is.EqualTo(5d));

    [Test]
    public void Local_DoesNotTouchGlobal()
    {
        var fn = Def("local t\nset t = 1\nset g = 99\nreturn t");
        Assert.That(Call(fn), Is.EqualTo(1d));
    }

    [Test]
    public void Set_NonLocal_WritesGlobal()
    {
        var globals = new VariableStore();
        var fn = Def("set g = 7\nreturn 0");
        ScriptFunctionEvaluator.Evaluate(fn, new object[0], new EvalContext(globals, new ScriptScopeStack()));
        Assert.That(globals.GetNumber("g"), Is.EqualTo(7d));
    }

    [Test]
    public void While_Loop_InFunction()
    {
        var fn = Def("set i = 0\nwhile i < 3\nset i = i + 1\nendwhile\nreturn i");
        Assert.That(Call(fn), Is.EqualTo(3d));
    }

    [Test]
    public void Recursion_Works() =>
        Assert.That(Call(Def("if a <= 0\nreturn 0\nelse\nreturn a + fib(a - 1)\nendif"), 3d), Is.EqualTo(6d));

    [Test]
    public void Dialogue_InFunction_IsRejected()
    {
        var ex = Assert.Throws<ParseException>(() =>
            new DslParser().Parse("function f()\nalice: hi\nendfunction", "t"));
        Assert.That(ex.Message, Does.Contain("function"));
    }
}
```

Замечание по `Recursion_Works`: рекурсивный вызов `fib` в `CallExpression` внутри тела функции — `ScriptFunctionEvaluator` должен разрешать вызовы других функций через `EvalContext` (передать реестр функций). Добавить в `EvalContext` поле `Functions` (словарь имён) — поправить Task 4: `EvalContext(VariableStore globals, ScriptScopeStack scopes, IReadOnlyDictionary<string, FunctionDefinition> functions = null)`.

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** `FunctionDefinition`, `ScriptFunctionEvaluator` (чистые операторы, локальный фрейм, return, рекурсия через `EvalContext.Functions`), проверку чистоты в `DslParser`, и `EvalContext.Functions`.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +6 тестов).
- [ ] **Step 5: Commit** → `feat: pure functions with params, locals and return`.

---

## Task 8: `gosub` с параметрами, локальные фреймы, семантика `return`

**Files:**
- Modify: `Runtime/Commands/ScriptScopeStack.cs` (до полноценного: `Frames`, `RestoreFrames`, семантика записи «только объявленные имена»)
- Modify: `Runtime/Commands/Builtin/GosubCommand.cs`, `ReturnCommand.cs`
- Modify: `Runtime/Commands/StoryContext.cs`, `PlaybackController.cs`
- Test: `Tests/Runtime/GosubScopeTests.cs`

**Interfaces:**
- Consumes: `GosubCommand` с args (Task 6), `EvalContext` (Task 4/7).
- Produces (Task 10): `public class ScriptScopeStack { public void Push(); public void Pop(); public void Declare(string name); public bool TryGet(string name, out object value); public void Set(string name, object value); public IReadOnlyList<Dictionary<string, object>> Frames { get; } public void RestoreFrames(...); }` — `EvalContext.GetVariable`/`SetVariable` уже используют его (Task 4).
  - `GosubCommand(int targetIndex, IReadOnlyList<string> paramNames, IReadOnlyList<IExpression> args)` — `Execute`: вычислить args в скоупе вызывающего → `ctx.Scopes.Push()`, объявить `paramNames` с значениями, `pointer.Push(return)`, прыжок.
  - `ReturnCommand` — `Execute`: снять `ctx.Scopes` (`Pop`), `pointer.TryPop` → прыжок; если `return <expr>` встречен в `function` — обрабатывает `ScriptFunctionEvaluator`, не рантайм-команда. `return` вне `function`/`gosub`-метки — уже `ParseException` (Task 5).
  - `BindParamsCommand`/`LocalDeclCommand` — **не создавать**: `params`/`local` в метке опускаются при понижении (Task 6), их имена кладутся в `GosubCommand.paramNames`; `EvalContext.SetVariable` пишет в фрейм только имена, объявленные в нём (`params` + `local`).
- Решение (обязательное): `params`/`local` в метке опускаются при понижении, имена параметров — в `GosubCommand.paramNames`; `local` учитывается тем, что `EvalContext.SetVariable` пишет в фрейм только объявленные имена.

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/GosubScopeTests.cs` (прогон через `CoroutineTestUtil`):

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class GosubScopeTests
{
    [Test]
    public void Gosub_BindsParams_AndReturns()
    {
        // script:
        //   set g = 1
        //   gosub greet("Bob")
        //   label greet
        //   params name
        //   set g = 2      // не local → пишет глобал
        //   return
        // прогнать; ожидать g == 2 после возврата, param name доступен внутри
    }

    [Test]
    public void Gosub_ArgCountMismatch_IsCompileError()
    {
        // gosub greet("x") в метку с params a, b → ParseException
    }

    [Test]
    public void Local_ShadowsGlobal_InsideGosub()
    {
        // set g = 1; gosub f(); label f / params p / local g / set g = 5 / return → после возврата глобал g == 1
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** `ScriptScopeStack` (полный), `GosubCommand` (args + paramNames + фрейм), `ReturnCommand` (снятие фрейма), `StoryContext.Scopes`, `PlaybackController` (создание/передача `EvalContext` и `Scopes` в `StoryContext`). Компилятор: проверить число аргументов `gosub` против `params` метки (ошибка компиляции при несовпадении); `gosub` без args в метку без `params` — прежнее поведение.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +3 теста).
- [ ] **Step 5: Commit** → `feat: gosub parameters and local scope frames`.

---

## Task 9: `include` (многофайловость) + источник `(файл, строка)`

**Files:**
- Modify: `Runtime/Parsing/DslParser.cs` (или новый `Runtime/Parsing/IncludeResolver.cs`) — резолв и объединение
- Modify: `Runtime/Parsing/ScriptCompiler.cs` (метки по файлам, дубликаты)
- Modify: `Editor/NovelScriptImporter.cs`, `Editor/NovelCommandDependency.cs` (зависимость от включённых файлов)
- Test: `Tests/Runtime/IncludeTests.cs`, `Tests/Editor/NovelScriptImporterTests.cs` (дополнить)

**Interfaces:**
- Consumes: `ParsedScript` (Task 5), `NovelScript` (Task 6).
- Produces: `public static class IncludeResolver { public static string MergeEntry(string entrySource, Func<string, string> loadInclude); }` — или встроено в импортёр. Правила спеки §3.9: `include` только в начале входного скрипта, транзитивно, цикл → `ParseException`; метки глобально уникальны; каждая команда несёт `SourceRef` (файл+строка) — `NovelScript` должен хранить `SourceRef[]` по индексу команды (добавить поле `SourceRefs`).

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/IncludeTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;

public class IncludeTests
{
    [Test]
    public void Include_MergesLabels()
    {
        // entry: include "b.nfscript" + jump chapter2; b: label chapter2 ...
        // ожидать: метка chapter2 резолвится, ошибки "Undefined label" нет
    }

    [Test]
    public void Include_Cycle_Throws()
    {
        // a включает b, b включает a → ParseException
    }

    [Test]
    public void Include_DuplicateLabel_Throws()
    {
        // две метки с одним именем в разных файлах → ParseException
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** резолв `include` (читает файлы через переданный `Func<string,string>`, в импортёре — `File.ReadAllText` по пути относительно входного скрипта/`Assets`), объединение в один `ParsedScript`/`NovelScript` с `SourceRefs`, проверки цикла/дубликатов, и зависимость импортёра (регистрировать включённые файлы как custom dependency — по образцу `NovelCommandDependency`).
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +3 теста).
- [ ] **Step 5: Commit** → `feat: include directive and per-command source refs`.

---

## Task 10: Сейвы v3 (double, List/Dict, фреймы `gosub`) + миграция v2

**Files:**
- Modify: `Runtime/SaveLoad/SaveData.cs`, `PlaybackSnapshot.cs`, `JsonSaveStorage.cs`, `SaveLoadController.cs`
- Modify: `Runtime/Commands/PlaybackController.cs` (снапшот фреймов)
- Test: `Tests/Runtime/SaveLoad/SaveV3MigrationTests.cs` (+ дополнить `SaveLoadRoundTripTests.cs`)

**Interfaces:**
- Consumes: `ScriptValueConverter` (Task 1), `ScriptScopeStack` (Task 8), `JsonSaveStorage` (существующий).
- Produces: `SaveData` v3: `public int SchemaVersion;` (3), `public List<CallFrameSave> CallStack;` где `public class CallFrameSave { public ScriptPosition Position; public Dictionary<string, object> Variables; }` (заменяет `ScriptPosition[] CallStack`), `Variables` — типизированные. `JsonSaveStorage.CurrentSchemaVersion = 3`. `PlaybackSnapshot.CallStack` → `List<(int returnIndex, Dictionary<string,object> locals)>` (или параллельный `ScopeStack` в снапшоте). Миграция: при `Load` версии 2 — нормализовать числа в `double`, фреймы → пустые локали (через `ScriptValueConverter`).

- [ ] **Step 1: Падающий тест**

`Tests/Runtime/SaveLoad/SaveV3MigrationTests.cs`:

```csharp
using NUnit.Framework;
using NovelForge.Runtime;
using System.Collections.Generic;
using System.IO;

public class SaveV3MigrationTests
{
    [Test]
    public void Load_V2Variables_NormalizesNumbersToDouble()
    {
        // записать JSON-файл со SchemaVersion=2 и Variables {"x": 5} (целое)
        // Load → переменная x это double 5d
    }

    [Test]
    public void RoundTrip_ListAndMap_InVariables()
    {
        // Save с Variables {"l": List, "m": Dictionary} → Load → List<object>/Dictionary<string,object>
    }

    [Test]
    public void Gosub_Locals_SurviveSaveLoad()
    {
        // сохранить посреди gosub с локалью → загрузить → локаль на месте, return возвращается правильно
    }
}
```

- [ ] **Step 2: Запустить — падает.**
- [ ] **Step 3: Реализовать** v3-схему, конвертер в `JsonSaveStorage` (settings с `ScriptValueConverter`), фреймы в `CallStack`, миграцию v2→v3 в `Load`, и захват/восстановление фреймов в `PlaybackController`/`SaveLoadController`.
- [ ] **Step 4: Запустить — проходит** (`failed="0"`, +3 теста).
- [ ] **Step 5: Commit** → `feat: save schema v3 with typed values and gosub frames`.

---

## Tasks 11–14: Интеграция редактора (параллельные)

Общий контракт: все четыре потребляют `DslParser`/`ParsedScript` (Task 5) и `NovelScript` (Task 6). Каждая — отдельный сабагент, TDD по тому же шаблону (падающий тест → реализация → зелёный → commit). Команды запуска — EditMode-команда из Global Constraints.

**Task 11 — `GraphDocumentParser` на `DslParser`** (Files: Modify `Editor/GraphDocumentParser.cs`; Test `Tests/Editor/GraphDocumentParserExpressionTests.cs`). Цель: узлы по меткам строятся из `ParsedScript` (не regex), `GetReferencedLabels`/`GetBrokenReferences`/`GetUnreachableLabels`/`GetFallThroughTarget` работают с новыми операторами (`if`/`while`/`for`/`choice if`/`gosub args`/`include`). Сохранить раскладку `.nfgraph.json` и семантику узлов. Тесты: блок с `if/elseif`, с `choice if`, с `while`, с `gosub(args)`.

**Task 12 — хайлайтер + автодополнение** (Files: Modify `Editor/DslSyntaxHighlighter.cs`, `Editor/DslAutocompleteProvider.cs`; Tests: `Tests/Editor/DslSyntaxHighlighterExpressionTests.cs`, `Tests/Editor/DslAutocompleteProviderTests.cs`). Новые ключевые слова (`function endfunction while endwhile for endfor elseif break continue local params include not and or true false null`), операторы, экраны; автодополнение имён функций и переменных внутри выражений.

**Task 13 — `ScriptVariables` + линтер + `StoryWalker`** (Files: Modify `Editor/ScriptVariables.cs`, `Editor/Checks/ScriptLineChecks.cs`, `Editor/Checks/ScriptChecker.cs`, `Editor/Checks/StoryWalker.cs`; Tests: `Tests/Editor/ScriptVariablesExpressionTests.cs`, `Tests/Editor/Checks/ScriptLineChecksExpressionTests.cs`, `Tests/Editor/Checks/StoryWalkerExpressionTests.cs`). `ScriptVariables` — из `set`/`if`/`for` (новые формы). Новые проверки: число аргументов `gosub` vs `params`, `break`/`continue` вне цикла, `return <expr>` вне `function`, вызов несуществующей функции. `StoryWalker` — вычислять условия (заглушка контекста уже есть), обходить циклы с защитой от бесконечных, учитывать `choice if`/`for`/`while`.

**Task 14 — `ScriptDraftExporter`** (Files: Modify `Editor/Checks/ScriptDraftExporter.cs`; Test: `Tests/Editor/Checks/ScriptDraftExporterTests.cs` — если нет, создать). Выводить текст реплик/нарратива с корректной интерполяцией/экранами (без служебных команд).

Каждая задача заканчивается: `failed="0"`, свои N новых тестов, `git add <папка>`, commit `feat: ...`.

---

## Task 15: Полировка — IL2CPP, совместимость, документация

**Files:**
- Modify: `CHANGELOG.md`, `USAGE.md`, `README.md` (снять ложные/устаревшие утверждения по мере необходимости; задокументировать breaking-изменения и новый синтаксис)
- Test: `Tests/Runtime/BacklogEdgeCaseTests.cs` (дополнить фикстурами совместимости) — существующие скрипты 0.9.0 компилируются идентично.

**Steps:**
- [ ] **Step 1:** Добавить фикстуры «скрипт 0.9.0» (набор `set`/`if`/`choice`/`gosub` без новых фич) и тест, что их компиляция даёт те же команды, что и до рефакторинга (сравнить по количеству и типам команд — если точное сравнение затруднительно, проверить отсутствие `ParseException` и корректность прогона).
- [ ] **Step 2:** Обновить `CHANGELOG.md` (новая версия 0.10.0: язык выразительности; breaking-изменения §6–7 спеки), `USAGE.md` (справочник нового синтаксиса + ограничения `function`), `README.md` при необходимости.
- [ ] **Step 3:** IL2CPP smoke — `unity build TestProject~ --target StandaloneWindows64 --execute-method NovelForgeSmoke.BuildSmoke.Build --output-path <exe>`, запустить exe с `-batchmode -nographics -logFile <log>` и найти `NOVELFORGE_SMOKE PASS` (новые типы `List`/`Dictionary` и код без рефлексии не должны вырезаться).
- [ ] **Step 4:** Полный EditMode suite зелёный (`failed="0"`), полный PlayMode suite зелёный.
- [ ] **Step 5:** Commit → `docs: changelog and usage for DSL expression language`.

---

## Self-Review (чек-лист, прогоняет автор плана перед handoff)

1. **Spec coverage:** §3.1 → T1; §3.2 → T2; §3.3 → T3/T4; §3.4 → T5/T6; §3.5 → T7; §3.6 → T8; §3.7 → T6; §3.8 → T2/T5; §3.9 → T9; §4.1–4.5 → T3–T8; §5 → T11–14; §6 → T10; §7 → T5/T6; §8 → все тесты; §9 → T15.
2. **Placeholder scan:** заменить все «реализовать минимально» на реальные тела, где они определяют контракт (узлы выражений, `ValueOps`, понижение); прочие тела — за исполнителем, но сигнатуры и поведение заданы точно.
3. **Type consistency:** `EvalContext.GetVariable/SetVariable`, `ScriptScopeStack.Push/Pop/Declare/TryGet/Set`, `IExpression.Evaluate(EvalContext)`, `TextTemplate.Resolve(EvalContext)`, `GosubCommand(int, IReadOnlyList<string>, IReadOnlyList<IExpression>)`, `SaveData.CallStack` — единые во всех задачах. `EvalContext` получил поле `Functions` в T7 (обновить T4).
