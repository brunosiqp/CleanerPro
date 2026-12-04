using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var wpfDir = args[0]; var srcDir = args[1];
var paths = Directory.GetFiles(wpfDir, "*.dll").Concat(Directory.GetFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll"));
var resolver = new PathAssemblyResolver(paths.GroupBy(Path.GetFileName).Select(g => g.First()));
using var mlc = new MetadataLoadContext(resolver);
var asms = new[] { "PresentationFramework", "PresentationCore", "WindowsBase" }.Select(n => mlc.LoadFromAssemblyPath(Path.Combine(wpfDir, n + ".dll"))).ToList();

// property name -> list of types (enum or known static-value classes)
var map = new Dictionary<string, HashSet<Type>>();
foreach (var a in asms) foreach (var t in a.GetTypes().Where(t => t.IsPublic))
{
    foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        Add(p.Name, p.PropertyType);
    // attached: static GetX methods
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name.StartsWith("Get") && m.GetParameters().Length == 1))
        Add(t.Name + "." + m.Name[3..], m.ReturnType);
}
void Add(string name, Type type)
{
    var u = Nullable.GetUnderlyingType(type) ?? type;
    if (!(u.IsEnum || u.Name is "FontWeight" or "FontStyle" or "FontStretch" or "Cursor")) return;
    if (!map.TryGetValue(name, out var set)) map[name] = set = new HashSet<Type>();
    set.Add(u);
}
HashSet<string> Names(Type t)
{
    if (t.IsEnum) return t.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var holder = t.Name switch { "FontWeight" => "FontWeights", "FontStyle" => "FontStyles", "FontStretch" => "FontStretches", _ => "Cursors" };
    var ht = asms.SelectMany(a => a.GetTypes()).First(x => x.Name == holder);
    return ht.GetProperties(BindingFlags.Public | BindingFlags.Static).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
}

int problems = 0, checkedCount = 0;
foreach (var file in Directory.GetFiles(srcDir, "*.xaml", SearchOption.AllDirectories).Where(f => { var n = f.Replace('\\', '/'); return !n.Contains("/obj/") && !n.Contains("/bin/"); }))
{
    var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
    foreach (var el in doc.Descendants())
    {
        var pairs = new List<(string prop, string val, int line)>();
        foreach (var at in el.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.NamespaceName == ""))
            pairs.Add((at.Name.LocalName, at.Value, ((System.Xml.IXmlLineInfo)at).LineNumber));
        if (el.Name.LocalName == "Setter" && el.Attribute("Property") is { } pa && el.Attribute("Value") is { } va)
            pairs.Add((pa.Value.Split('.').Length == 2 && char.IsUpper(pa.Value[0]) && !pa.Value.StartsWith("(") ? pa.Value : pa.Value.Split('.').Last(), va.Value, ((System.Xml.IXmlLineInfo)va).LineNumber));
        foreach (var (prop0, val, line) in pairs)
        {
            if (val.StartsWith("{")) continue;
            // Falsos positivos conhecidos: o conversor aceita "Ctrl" (apelido de Control) e "Source" é caminho, não animação.
            if (prop0 == "Modifiers" || prop0 == "Source") continue;
            var prop = prop0;
            if (!map.TryGetValue(prop, out var types))
            {
                if (prop.Contains('.') && map.TryGetValue(prop.Split('.').Last(), out types)) { } else continue;
            }
            checkedCount++;
            var parts = val.Split(',', '+').Select(p => p.Trim()).Where(p => p.Length > 0);
            bool ok = types.Any(t => parts.All(p => Names(t).Contains(p)));
            if (!ok) { problems++; Console.WriteLine($"{Path.GetFileName(file)}:{line}  {prop}=\"{val}\"  (esperado: {string.Join(" | ", types.Select(t => t.Name))})"); }
        }
    }
}
Console.WriteLine($"checked {checkedCount} values, problems {problems}");
return problems == 0 ? 0 : 1;
