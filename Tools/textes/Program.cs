// Relève les textes français affichés (littéraux C#, modèles à trous compris, champs des .tres et des .tscn)
// et donne ceux qui n'ont pas encore d'anglais dans Locale/en.po.
//   dotnet run --project Tools/textes            liste les oublis ; code de sortie 1 s'il y en a
//   dotnet run --project Tools/textes -- ajouter les ajoute à la fin de Locale/en.po, à traduire
// Un texte qui ne se traduit pas (messages techniques) va dans Tools/textes/ignores.txt.
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "project.godot")))
{
    root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("À lancer depuis le dossier du projet.");
}


var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
Regex letters = new(@"\p{L}{2,}"), code = new(@"^[a-z0-9_./:%\-{}#*=+|]+$"), pascal = new(@"^[A-Za-z0-9_/.:{}]+$");

void Add(string text, string where)
{
    if (!letters.IsMatch(Regex.Replace(text, @"\{\d+\}", ""))) return;
    if (text.Contains("res://") || text.Contains("user://") || text.StartsWith("--")) return;
    bool upper = text == text.ToUpperInvariant() && letters.IsMatch(text);
    // Un mot seul, sans espace ni accent, est presque toujours un identifiant.
    if (code.IsMatch(text) || (pascal.IsMatch(text) && !upper)) return;
    found.TryAdd(text, where);
}

foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "Scripts"), "*.cs", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(Path.Combine(root, "Source"), "*.cs", SearchOption.AllDirectories)).Order())
{
    if (file.Contains("Probes") || file.EndsWith("Phrasebook.cs") || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
    string name = Path.GetFileNameWithoutExtension(file);
    foreach (var node in tree.GetRoot().DescendantNodes())
    {
        bool chain = node is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } b && Pieces(b).Any(p => p is InterpolatedStringExpressionSyntax || p.IsKind(SyntaxKind.StringLiteralExpression));
        if (!chain && node is not InterpolatedStringExpressionSyntax && !node.IsKind(SyntaxKind.StringLiteralExpression)) continue;
        if (node.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } up) continue;
        if (Skipped(node) || file.EndsWith("Glyphs.cs")) continue; // là, le français sert à reconnaître un bouton
        int hole = 0;
        var text = new StringBuilder();
        foreach (var piece in chain ? Pieces((BinaryExpressionSyntax)node) : [(ExpressionSyntax)node])
        {
            if (piece is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } l) text.Append(l.Token.ValueText);
            else if (piece is InterpolatedStringExpressionSyntax i)
                foreach (var part in i.Contents) text.Append(part is InterpolatedStringTextSyntax t ? t.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}") : $"{{{hole++}}}");
            else text.Append($"{{{hole++}}}");
        }
        Add(text.ToString(), name);
    }
}

IEnumerable<ExpressionSyntax> Pieces(BinaryExpressionSyntax b) =>
    (b.Left is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } l ? Pieces(l) : [b.Left]).Append(b.Right);

bool Skipped(Microsoft.CodeAnalysis.SyntaxNode node)
{
    foreach (var up in node.Ancestors())
    {
        if (up is AttributeSyntax or ThrowStatementSyntax or ThrowExpressionSyntax) return true;
        if (up is InvocationExpressionSyntax call)
        {
            string f = call.Expression.ToString();
            if (f.StartsWith("Log.") || f.StartsWith("GD.") || f.Contains("SetShaderParameter") || f.EndsWith("StartsWith") || f.EndsWith("Contains") || f == "Probe") return true;
        }
        if (up is ObjectCreationExpressionSyntax c && c.Type.ToString().EndsWith("Exception")) return true;
        if (up is StatementSyntax or MemberDeclarationSyntax) break;
    }
    return false;
}

foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "Data"), "*.tres", SearchOption.AllDirectories).Order())
{
    foreach (Match m in Regex.Matches(File.ReadAllText(file), @"^(\w+) = (.*?)(?=^\w+ = |^\[|\z)", RegexOptions.Multiline | RegexOptions.Singleline))
    {
        foreach (Match s in Regex.Matches(m.Groups[2].Value, "(?<!\\w)\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline))
        {
            string text = s.Groups[1].Value.Replace("\\\"", "\"").Replace("\\n", "\n").Replace("\\\\", "\\");
            if (Regex.IsMatch(m.Groups[1].Value, "Animation|Model|^Id$|Visual|Icon|Bone|Path|Variants|Sources")) continue;
            Add(text, Path.GetRelativePath(Path.Combine(root, "Data"), file).Replace('\\', '/').Replace(".tres", "") + ":" + m.Groups[1].Value);
        }
    }
}

foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "Scenes"), "*.tscn", SearchOption.AllDirectories).Order())
{
    foreach (Match m in Regex.Matches(File.ReadAllText(file), "^(?:text|tooltip_text|placeholder_text|Title|Asleep|metadata/(?:prompt|text)) = \"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Multiline))
    {
        Add(m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\""), Path.GetFileNameWithoutExtension(file));
    }
}

string Escape(string t) => t.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t");

string table = Path.Combine(root, "Locale", "en.po"), ignored = Path.Combine(root, "Tools", "textes", "ignores.txt");
var known = File.ReadLines(table).Where(l => l.StartsWith("msgid \"")).Select(l => l[7..^1]).Concat(File.ReadLines(ignored)).ToHashSet();
var missing = found.Select(f => (Text: Escape(f.Key), Where: f.Value)).Where(f => !known.Contains(f.Text)).DistinctBy(f => f.Text).ToList();
foreach ((string text, string where) in missing) Console.WriteLine($"{where} : {text}");
Console.WriteLine($"Textes : {found.Count} relevés, {missing.Count} sans anglais.");
if (args.Contains("ajouter"))
{
    File.AppendAllText(table, string.Concat(missing.Select(m => $"\n#: {m.Where}\nmsgid \"{m.Text}\"\nmsgstr \"\"\n")));
    return 0;
}

return missing.Count == 0 ? 0 : 1;
