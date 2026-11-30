// FoNNamer — typemap builder + anchor renamer for de4dot-cleaned Force of Nature assemblies.
//
// Modes:
//   FoNNamer.exe map    <origReadableTree> <cleanTree> <outTypemap.tsv>
//       Builds original-token -> cleaned-token maps by matching per-member decompiled blocks
//       between the orig readable tree (#=q names) and the de4dot-cleaned tree, then voting
//       per outer type. Writes <outTypemap.tsv> and membermap<suffix>.tsv next to it.
//
//   FoNNamer.exe rename <origExe> <cleanExe> <typemap.tsv> <membermap.tsv> <anchors.tsv> <outExe> <log.tsv>
//       Applies semantic names (from hookmap/docs) to the cleaned assembly.
//       Anchors are addressed by ORIGINAL metadata tokens (stable, documented in .agents/docs).
//
// Anchor TSV directives (tab-separated: kind, tokenOrName, newName):
//   type           0x02......            rename type by original token
//   type-by-name   #=q....               rename type by original obfuscated full name
//   type-of-field  0x04......            rename the FieldType of that original field
//   type-returns   0x06......            rename the ReturnType (or first generic arg) of that original method
//   member         0x06..../0x04../..    rename method/field/property/event by original token
//                                        (property accessors map to their property; "GetXxx" -> property "Xxx")
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;

static class Namer
{
    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 4 && args[0] == "map") return Map(args);
            if (args.Length >= 8 && args[0] == "rename") return Rename(args);
            if (args.Length >= 3 && args[0] == "dumpnorm")
            {
                // debug: dump normalized blocks of a file: dumpnorm <file> <outFile> [stage]
                int stage = args.Length >= 4 ? int.Parse(args[3]) : 2;
                string text = File.ReadAllText(args[1]);
                var ms = ReTokMatch.Matches(text);
                var sb = new StringBuilder();
                for (int i = 0; i < ms.Count; i++)
                {
                    int start = EndOfLine(text, ms[i].Index + ms[i].Length);
                    int end = (i + 1 < ms.Count) ? ms[i + 1].Index : text.Length;
                    string norm = Normalize(text.Substring(start, end - start), stage);
                    sb.AppendLine("=== " + ms[i].Groups[1].Value + " " + Sha1(norm));
                    sb.AppendLine(norm);
                }
                File.WriteAllText(args[2], sb.ToString());
                Console.WriteLine("dumped " + ms.Count + " blocks -> " + args[2]);
                return 0;
            }
            Usage();
            return 1;
        }
        catch (Exception ex) { Console.WriteLine("FAILED: " + ex); return 2; }
    }

    // ---------- shared ----------

    static readonly Regex ReTok = new Regex(@"// Token: 0x[0-9A-Fa-f]{8}[^\r\n]*", RegexOptions.Compiled);
    static readonly Regex ReTokMatch = new Regex(@"// Token: (0x[0-9A-Fa-f]{8})", RegexOptions.Compiled);

    static readonly Regex ReObf = new Regex(@"\#=q[A-Za-z0-9_\$]+={0,2}", RegexOptions.Compiled);
    static readonly Regex ReD4T = new Regex(@"\b(?:G?Class|G?Struct|G?Enum|G?Interface|G?Delegate)\d+\b", RegexOptions.Compiled);
    static readonly Regex ReD4M = new Regex(@"\b[A-Za-z][A-Za-z0-9]*_\d+\b", RegexOptions.Compiled);
    static readonly Regex ReAt = new Regex(@"@[A-Za-z][A-Za-z0-9]*", RegexOptions.Compiled);
    static readonly Regex ReCompGen = new Regex(@"[<>]{1,2}[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);
    // aggressive: any identifier NOT preceded by '.' (incl. keywords) -> @ ; dot-preceded non-PascalCase -> @
    static readonly Regex ReAnyIdent = new Regex(@"(?<![\w.])@?[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);
    static readonly Regex ReDotLower = new Regex(@"(?<=\.)@?[a-z@][A-Za-z0-9_]*", RegexOptions.Compiled);
    static readonly Regex ReWs = new Regex(@"\s+", RegexOptions.Compiled);

    class Seg { public bool IsStr; public string Text; }

    // Split source into code/string-literal segments (handles "...", @"...", '...').
    static List<Seg> SplitStrings(string text)
    {
        var segs = new List<Seg>();
        var code = new StringBuilder();
        int i = 0, n = text.Length;
        while (i < n)
        {
            char c = text[i];
            if (c == '"' || c == '\'')
            {
                if (code.Length > 0) { segs.Add(new Seg { IsStr = false, Text = code.ToString() }); code.Clear(); }
                bool verbatim = c == '"' && i > 0 && text[i - 1] == '@';
                var s = new StringBuilder();
                s.Append(c); i++;
                while (i < n)
                {
                    char d = text[i];
                    s.Append(d);
                    if (!verbatim && d == '\\') { if (i + 1 < n) s.Append(text[i + 1]); i += 2; continue; }
                    i++;
                    if (verbatim && d == '"')
                    {
                        if (i < n && text[i] == '"') { s.Append('"'); i++; continue; }
                        break;
                    }
                    if (!verbatim && d == c) break;
                }
                segs.Add(new Seg { IsStr = true, Text = s.ToString() });
            }
            else { code.Append(c); i++; }
        }
        if (code.Length > 0) segs.Add(new Seg { IsStr = false, Text = code.ToString() });
        return segs;
    }

    static string Normalize(string text, int stage)
    {
        text = ReTok.Replace(text, "");
        var segs = SplitStrings(text);
        var sb = new StringBuilder();
        foreach (var s in segs)
        {
            if (s.IsStr) { sb.Append(stage >= 3 ? "@S@" : s.Text); continue; }
            string t = s.Text;
            t = ReObf.Replace(t, "@");
            t = ReD4T.Replace(t, "@");
            t = ReD4M.Replace(t, "@");
            t = ReAt.Replace(t, "@");
            if (stage >= 2)
            {
                t = ReCompGen.Replace(t, "@");
                t = ReDotLower.Replace(t, "@");
                t = ReAnyIdent.Replace(t, "@");
            }
            sb.Append(t);
        }
        return ReWs.Replace(sb.ToString(), " ").Trim();
    }

    static uint ParseTok(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
        return Convert.ToUInt32(s, 16);
    }

    static string Hex(uint t) { return "0x" + t.ToString("X8"); }

    static string Sha1(string s)
    {
        using (var sha = SHA1.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")));
    }

    static void Add<T>(Dictionary<string, List<T>> d, string k, T v)
    {
        List<T> l;
        if (!d.TryGetValue(k, out l)) d[k] = l = new List<T>();
        l.Add(v);
    }

    // ---------- map mode ----------

    class Block { public string Token; public string HashA; public string HashB; }

    class FileEntry
    {
        public string Path;
        public string OuterToken;
        public List<Block> Blocks = new List<Block>();
    }

    static FileEntry ParseFile(string path)
    {
        string text = File.ReadAllText(path);
        var fe = new FileEntry { Path = path };
        var ms = ReTokMatch.Matches(text);
        if (ms.Count == 0) return null;
        foreach (Match m in ms)
            if (m.Groups[1].Value.StartsWith("0x02", StringComparison.OrdinalIgnoreCase))
            { fe.OuterToken = m.Groups[1].Value.ToLowerInvariant(); break; }
        if (fe.OuterToken == null) return null;
        for (int i = 0; i < ms.Count; i++)
        {
            int start = EndOfLine(text, ms[i].Index + ms[i].Length);
            int end = (i + 1 < ms.Count) ? ms[i + 1].Index : text.Length;
            string seg = text.Substring(start, end - start);
            fe.Blocks.Add(new Block
            {
                Token = ms[i].Groups[1].Value.ToLowerInvariant(),
                HashA = Sha1(Normalize(seg, 2)),
                HashB = Sha1(Normalize(seg, 3))
            });
        }
        return fe;
    }

    static int EndOfLine(string text, int idx)
    {
        while (idx < text.Length && text[idx] != '\n') idx++;
        return idx < text.Length ? idx + 1 : idx;
    }

    static int Map(string[] args)
    {
        string origDir = args[1], cleanDir = args[2], outTsv = args[3];
        string fn = Path.GetFileName(outTsv);
        string memberTsv = Path.Combine(Path.GetDirectoryName(outTsv),
            fn.StartsWith("typemap") ? "membermap" + fn.Substring("typemap".Length) : fn + ".members.tsv");

        var origFiles = Directory.GetFiles(origDir, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(ParseFile).Where(f => f != null).ToList();
        var cleanFiles = Directory.GetFiles(cleanDir, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(ParseFile).Where(f => f != null).ToList();
        Console.WriteLine("orig: " + origFiles.Count + " files / " + origFiles.Sum(f => f.Blocks.Count) + " blocks; clean: " +
            cleanFiles.Count + " files / " + cleanFiles.Sum(f => f.Blocks.Count) + " blocks");

        var memberPairs = new List<string[]>();
        MatchBlocks(origFiles, cleanFiles, b => b.HashA, memberPairs, "A(strings)");
        MatchBlocks(origFiles, cleanFiles, b => b.HashB, memberPairs, "B(no-strings)");

        var blockOwnerOrig = new Dictionary<string, string>();
        foreach (var f in origFiles) foreach (var b in f.Blocks) blockOwnerOrig[b.Token] = f.OuterToken;
        var blockOwnerClean = new Dictionary<string, string>();
        foreach (var f in cleanFiles) foreach (var b in f.Blocks) blockOwnerClean[b.Token] = f.OuterToken;

        var votes = new Dictionary<string, Dictionary<string, int>>();
        foreach (var p in memberPairs)
        {
            string oo, co;
            if (!blockOwnerOrig.TryGetValue(p[0], out oo)) continue;
            if (!blockOwnerClean.TryGetValue(p[1], out co)) continue;
            Dictionary<string, int> d;
            if (!votes.TryGetValue(oo, out d)) votes[oo] = d = new Dictionary<string, int>();
            int c; d.TryGetValue(co, out c); d[co] = c + 1;
        }

        int mapped = 0, lowconf = 0;
        using (var w = new StreamWriter(outTsv, false, new UTF8Encoding(false)))
        {
            foreach (var kv in votes.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var best = kv.Value.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
                int top = best[0].Value;
                int second = best.Count > 1 ? best[1].Value : 0;
                bool conf = top >= 2 && top >= second * 2;
                if (!conf) lowconf++;
                w.WriteLine(kv.Key + "\t" + best[0].Key + "\t" + top + "\t" + second + (conf ? "" : "\tLOWCONF"));
                mapped++;
            }
        }
        using (var w = new StreamWriter(memberTsv, false, new UTF8Encoding(false)))
        {
            foreach (var p in memberPairs)
                w.WriteLine(p[0] + "\t" + p[1]);
        }
        Console.WriteLine("member pairs: " + memberPairs.Count + " -> " + memberTsv);
        Console.WriteLine("types mapped: " + mapped + " (lowconf " + lowconf + ") -> " + outTsv);
        return 0;
    }

    static void MatchBlocks(List<FileEntry> orig, List<FileEntry> clean, Func<Block, string> hashOf,
        List<string[]> outPairs, string label)
    {
        var matchedOrig = new HashSet<string>(outPairs.Select(p => p[0]), StringComparer.Ordinal);
        var matchedClean = new HashSet<string>(outPairs.Select(p => p[1]), StringComparer.Ordinal);

        var oh = new Dictionary<string, List<Block>>();
        var ch = new Dictionary<string, List<Block>>();
        foreach (var f in orig) foreach (var b in f.Blocks)
            if (!matchedOrig.Contains(b.Token)) Add(oh, hashOf(b), b);
        foreach (var f in clean) foreach (var b in f.Blocks)
            if (!matchedClean.Contains(b.Token)) Add(ch, hashOf(b), b);

        int cnt = 0;
        foreach (var kv in oh)
        {
            List<Block> cl;
            if (!ch.TryGetValue(kv.Key, out cl)) continue;
            if (kv.Value.Count == 1 && cl.Count == 1)
            {
                outPairs.Add(new[] { kv.Value[0].Token, cl[0].Token });
                matchedOrig.Add(kv.Value[0].Token); matchedClean.Add(cl[0].Token);
                cnt++;
            }
            else if (kv.Value.Count == cl.Count && kv.Value.Count > 1)
            {
                var a = kv.Value.OrderBy(x => x.Token, StringComparer.Ordinal).ToList();
                var b = cl.OrderBy(x => x.Token, StringComparer.Ordinal).ToList();
                for (int i = 0; i < a.Count; i++)
                {
                    outPairs.Add(new[] { a[i].Token, b[i].Token });
                    matchedOrig.Add(a[i].Token); matchedClean.Add(b[i].Token);
                    cnt++;
                }
            }
        }
        Console.WriteLine("blocks matched " + label + ": +" + cnt);
    }

    // ---------- rename mode ----------

    class Anchor { public string Kind, Arg, Name; }

    static Dictionary<uint, uint> _map = new Dictionary<uint, uint>();         // type tokens orig -> clean
    static Dictionary<uint, uint> _memberMap = new Dictionary<uint, uint>();   // any token orig -> clean
    static HashSet<uint> _revMap = new HashSet<uint>();                        // clean type tokens that are mapped
    static readonly Regex ReD4TName = new Regex(@"^(?:G?Class|G?Struct|G?Enum|G?Interface|G?Delegate)\d+$", RegexOptions.Compiled);
    static ModuleDefinition _orig, _clean;
    static List<string> _log = new List<string>();
    static HashSet<uint> _doneClean = new HashSet<uint>();

    static string Canon(TypeReference t, bool isOrigSide)
    {
        if (t == null) return "?";
        var gi = t as GenericInstanceType;
        if (gi != null) return "G{" + Canon(gi.ElementType, isOrigSide) + "|" + string.Join(",", gi.GenericArguments.Select(a => Canon(a, isOrigSide))) + "}";
        var at = t as ArrayType;
        if (at != null) return "A" + at.Rank + "{" + Canon(at.ElementType, isOrigSide) + "}";
        var br = t as ByReferenceType;
        if (br != null) return "R{" + Canon(br.ElementType, isOrigSide) + "}";
        var pt = t as PointerType;
        if (pt != null) return "P{" + Canon(pt.ElementType, isOrigSide) + "}";
        var om = t as OptionalModifierType;
        if (om != null) return Canon(om.ElementType, isOrigSide);
        var rm = t as RequiredModifierType;
        if (rm != null) return Canon(rm.ElementType, isOrigSide);
        var gp = t as GenericParameter;
        if (gp != null) return "!" + gp.Position;
        if (t.Scope is ModuleDefinition)
        {
            uint tk = t.MetadataToken.ToUInt32();
            string fn = t.FullName;
            if (isOrigSide)
            {
                uint ct;
                if (_map.TryGetValue(tk, out ct)) return "L:" + ct.ToString("X8");
                if (!fn.Contains("#=q")) return "N:" + fn; // surviving real name, identical on both sides
                return "LU:" + tk.ToString("X8"); // unmapped obfuscated local -> will not match
            }
            if (_revMap.Contains(tk)) return "L:" + tk.ToString("X8");
            if (!ReD4TName.IsMatch(t.Name) && !fn.Contains("#=q")) return "N:" + fn;
            return "L:" + tk.ToString("X8");
        }
        return "E:" + t.FullName;
    }

    static string MShape(MethodDefinition m, bool isOrigSide)
    {
        var sb = new StringBuilder();
        sb.Append(m.IsStatic ? "S" : "I");
        if (m.HasGenericParameters) sb.Append('g').Append(m.GenericParameters.Count);
        sb.Append(Canon(m.ReturnType, isOrigSide)).Append('(');
        sb.Append(string.Join(",", m.Parameters.Select(p => (p.IsOut ? "o" : "") + Canon(p.ParameterType, isOrigSide))));
        sb.Append(')');
        return sb.ToString();
    }

    static string FShape(FieldDefinition f, bool isOrigSide)
    {
        return (f.IsStatic ? "S" : "I") + Canon(f.FieldType, isOrigSide);
    }

    static string PShape(PropertyDefinition p, bool isOrigSide)
    {
        var acc = p.GetMethod ?? p.SetMethod;
        string st = acc != null ? (acc.IsStatic ? "S" : "I") : "?";
        var sb = new StringBuilder("P" + st + Canon(p.PropertyType, isOrigSide) + '(');
        if (p.HasParameters) sb.Append(string.Join(",", p.Parameters.Select(x => Canon(x.ParameterType, isOrigSide))));
        sb.Append(')');
        return sb.ToString();
    }

    static string EShape(EventDefinition e, bool isOrigSide)
    {
        return "EV" + Canon(e.EventType, isOrigSide);
    }

    static int Rename(string[] args)
    {
        string origExe = args[1], cleanExe = args[2], mapTsv = args[3], memberMapTsv = args[4],
               anchorsTsv = args[5], outExe = args[6], logTsv = args[7];

        foreach (var line in File.ReadAllLines(mapTsv))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            _map[ParseTok(parts[0])] = ParseTok(parts[1]);
            _revMap.Add(ParseTok(parts[1]));
        }
        foreach (var line in File.ReadAllLines(memberMapTsv))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            uint o = ParseTok(parts[0]), c = ParseTok(parts[1]);
            _memberMap[o] = c;
            if ((o >> 24) == 0x02) { _map[o] = c; _revMap.Add(c); } // nested/outer type blocks also matched
        }
        Console.WriteLine("type map: " + _map.Count + ", member map: " + _memberMap.Count);

        var anchors = new List<Anchor>();
        foreach (var line in File.ReadAllLines(anchorsTsv))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;
            anchors.Add(new Anchor { Kind = parts[0].Trim(), Arg = parts[1].Trim(), Name = parts[2].Trim() });
        }
        Console.WriteLine("anchors: " + anchors.Count);

        _orig = ModuleDefinition.ReadModule(origExe);
        _clean = ModuleDefinition.ReadModule(cleanExe);

        var globalNames = new HashSet<string>(_clean.Types.Where(t => t.Namespace == "").Select(t => t.Name), StringComparer.Ordinal);

        foreach (var a in anchors)
        {
            try { ApplyAnchor(a, globalNames); }
            catch (Exception ex) { Log("ERROR", a.Kind, a.Arg, "", "", a.Name, ex.Message.Split('\n')[0]); }
        }

        _clean.Write(outExe);
        File.WriteAllLines(logTsv, _log);
        int ok = _log.Count(l => l.StartsWith("OK"));
        Console.WriteLine("renamed OK: " + ok + " / " + anchors.Count + "  (log: " + logTsv + ")");
        Console.WriteLine("saved -> " + outExe);
        return 0;
    }

    static void Log(string status, string kind, string origTok, string cleanTok, string oldName, string newName, string note = "")
    {
        _log.Add(string.Join("\t", new[] { status, kind, origTok, cleanTok, oldName, newName, note }));
        if (!status.StartsWith("OK")) Console.WriteLine("[" + status + "] " + kind + " " + origTok + " -> " + newName + (note.Length > 0 ? "  (" + note + ")" : ""));
    }

    static TypeDefinition CleanOf(TypeDefinition origType)
    {
        if (origType == null) return null;
        uint ct;
        if (!_map.TryGetValue(origType.MetadataToken.ToUInt32(), out ct)) return null;
        return _clean.LookupToken((int)ct) as TypeDefinition;
    }

    static void ApplyAnchor(Anchor a, HashSet<string> globalNames)
    {
        switch (a.Kind)
        {
            case "type":
                RenameType(_orig.LookupToken((int)ParseTok(a.Arg)) as TypeDefinition, a.Name, globalNames, a);
                break;
            case "type-by-name":
                RenameType(_orig.Types.FirstOrDefault(t => t.FullName == a.Arg), a.Name, globalNames, a);
                break;
            case "type-of-field":
            {
                var f = _orig.LookupToken((int)ParseTok(a.Arg)) as FieldDefinition;
                if (f == null) { Log("NOTFOUND", a.Kind, a.Arg, "", "", a.Name, "field not found"); break; }
                RenameType(f.FieldType.Resolve(), a.Name, globalNames, a);
                break;
            }
            case "type-returns":
            {
                var m = _orig.LookupToken((int)ParseTok(a.Arg)) as MethodDefinition;
                if (m == null) { Log("NOTFOUND", a.Kind, a.Arg, "", "", a.Name, "method not found"); break; }
                var rt = m.ReturnType;
                var gi = rt as GenericInstanceType;
                if (gi != null && gi.GenericArguments.Count > 0) rt = gi.GenericArguments[0];
                RenameType(rt.Resolve(), a.Name, globalNames, a);
                break;
            }
            case "member":
                ApplyMemberAnchor(a);
                break;
            default:
                Log("ERROR", a.Kind, a.Arg, "", "", a.Name, "unknown directive");
                break;
        }
    }

    static void RenameType(TypeDefinition ot, string name, HashSet<string> globalNames, Anchor a)
    {
        if (ot == null) { Log("NOTFOUND", a.Kind, a.Arg, "", "", name, "orig type not resolved"); return; }
        var ct = CleanOf(ot);
        if (ct == null) { Log("NOMAP", a.Kind, Hex(ot.MetadataToken.ToUInt32()), "", ot.Name, name, "type not in typemap"); return; }
        if (_doneClean.Contains(ct.MetadataToken.ToUInt32())) { Log("SKIP-DONE", a.Kind, Hex(ot.MetadataToken.ToUInt32()), Hex(ct.MetadataToken.ToUInt32()), ct.Name, name); return; }
        if (ct.Name == name) { Log("OK-SAME", a.Kind, Hex(ot.MetadataToken.ToUInt32()), Hex(ct.MetadataToken.ToUInt32()), ct.Name, name); _doneClean.Add(ct.MetadataToken.ToUInt32()); return; }
        if (ct.Namespace == "" && globalNames.Contains(name)) { Log("COLLISION", a.Kind, Hex(ot.MetadataToken.ToUInt32()), Hex(ct.MetadataToken.ToUInt32()), ct.Name, name, "name taken"); return; }
        string old = ct.Name;
        ct.Name = name;
        if (ct.Namespace == "") { globalNames.Remove(old); globalNames.Add(name); }
        _doneClean.Add(ct.MetadataToken.ToUInt32());
        Log("OK", "type", Hex(ot.MetadataToken.ToUInt32()), Hex(ct.MetadataToken.ToUInt32()), old, name);
    }

    static void ApplyMemberAnchor(Anchor a)
    {
        uint tok = ParseTok(a.Arg);
        var prov = _orig.LookupToken((int)tok);
        var md = prov as MethodDefinition;
        var fd = prov as FieldDefinition;
        var pd = prov as PropertyDefinition;
        var ed = prov as EventDefinition;
        if (md == null && fd == null && pd == null && ed == null)
        { Log("NOTFOUND", a.Kind, a.Arg, "", "", a.Name, "token is not a member"); return; }

        // property accessor -> property
        if (md != null && (md.IsGetter || md.IsSetter))
        {
            var prop = md.DeclaringType.Properties.FirstOrDefault(p => p.GetMethod == md || p.SetMethod == md);
            if (prop != null) { pd = prop; md = null; }
        }

        TypeDefinition origDecl =
            md != null ? md.DeclaringType :
            fd != null ? fd.DeclaringType :
            pd != null ? pd.DeclaringType : ed.DeclaringType;
        var cleanDecl = CleanOf(origDecl);
        if (cleanDecl == null) { Log("NOMAP", a.Kind, a.Arg, "", origDecl.Name, a.Name, "declaring type not in typemap"); return; }

        string name = a.Name;
        if (pd != null && name.StartsWith("Get") && name.Length > 3 && char.IsUpper(name[3]))
            name = name.Substring(3); // property: drop Get prefix

        string origTokHex = Hex(tok);

        // path 1: exact member map
        uint ctk;
        if (pd != null && _memberMap.TryGetValue(pd.MetadataToken.ToUInt32(), out ctk))
        {
            var cp = _clean.LookupToken((int)ctk) as PropertyDefinition;
            if (cp != null) { ApplyRename(cp, cleanDecl, name, "property", origTokHex, cp.Name, "membermap"); return; }
        }
        if (md != null && _memberMap.TryGetValue(md.MetadataToken.ToUInt32(), out ctk))
        {
            var cm = _clean.LookupToken((int)ctk) as MethodDefinition;
            if (cm != null)
            {
                // if the clean member is a property accessor too, prefer renaming its property
                var cprop = (cm.IsGetter || cm.IsSetter)
                    ? cleanDecl.Properties.FirstOrDefault(p => p.GetMethod == cm || p.SetMethod == cm) : null;
                if (cprop != null)
                {
                    string pn = a.Name;
                    if (pn.StartsWith("Get") && pn.Length > 3 && char.IsUpper(pn[3])) pn = pn.Substring(3);
                    ApplyRename(cprop, cleanDecl, pn, "property", origTokHex, cprop.Name, "membermap");
                }
                else ApplyRename(cm, cleanDecl, name, "method", origTokHex, cm.Name, "membermap");
                return;
            }
        }
        if (fd != null && _memberMap.TryGetValue(fd.MetadataToken.ToUInt32(), out ctk))
        {
            var cf = _clean.LookupToken((int)ctk) as FieldDefinition;
            if (cf != null) { ApplyRename(cf, cleanDecl, name, "field", origTokHex, cf.Name, "membermap"); return; }
        }
        if (ed != null && _memberMap.TryGetValue(ed.MetadataToken.ToUInt32(), out ctk))
        {
            var ce = _clean.LookupToken((int)ctk) as EventDefinition;
            if (ce != null) { ApplyRename(ce, cleanDecl, name, "event", origTokHex, ce.Name, "membermap"); return; }
        }

        // path 2: shape matching
        if (md != null)
        {
            string shape = MShape(md, true);
            var sib = md.DeclaringType.Methods.Where(m => MShape(m, true) == shape).OrderBy(m => m.MetadataToken.ToUInt32()).ToList();
            var cands = cleanDecl.Methods.Where(m => MShape(m, false) == shape).OrderBy(m => m.MetadataToken.ToUInt32()).ToList();
            PickAndRename(cands, sib.IndexOf(md), cleanDecl, name, "method", origTokHex, md.Name);
        }
        else if (fd != null)
        {
            string shape = FShape(fd, true);
            var sib = fd.DeclaringType.Fields.Where(f => FShape(f, true) == shape).OrderBy(f => f.MetadataToken.ToUInt32()).ToList();
            var cands = cleanDecl.Fields.Where(f => FShape(f, false) == shape).OrderBy(f => f.MetadataToken.ToUInt32()).ToList();
            PickAndRename(cands, sib.IndexOf(fd), cleanDecl, name, "field", origTokHex, fd.Name);
        }
        else if (pd != null)
        {
            string shape = PShape(pd, true);
            var sib = pd.DeclaringType.Properties.Where(p => PShape(p, true) == shape).OrderBy(p => p.MetadataToken.ToUInt32()).ToList();
            var cands = cleanDecl.Properties.Where(p => PShape(p, false) == shape).OrderBy(p => p.MetadataToken.ToUInt32()).ToList();
            PickAndRename(cands, sib.IndexOf(pd), cleanDecl, name, "property", origTokHex, pd.Name);
        }
        else
        {
            string shape = EShape(ed, true);
            var sib = ed.DeclaringType.Events.Where(e => EShape(e, true) == shape).OrderBy(e => e.MetadataToken.ToUInt32()).ToList();
            var cands = cleanDecl.Events.Where(e => EShape(e, false) == shape).OrderBy(e => e.MetadataToken.ToUInt32()).ToList();
            PickAndRename(cands, sib.IndexOf(ed), cleanDecl, name, "event", origTokHex, ed.Name);
        }
    }

    static void PickAndRename<T>(List<T> cands, int origIdx, TypeDefinition cleanDecl, string name,
        string kind, string origTok, string origName) where T : class, IMemberDefinition
    {
        if (cands.Count == 0) { Log("NOTFOUND", kind, origTok, Hex(cleanDecl.MetadataToken.ToUInt32()), origName, name, "no shape-matching candidate in " + cleanDecl.Name); return; }
        T sel = null;
        string how = "unique";
        if (cands.Count == 1) sel = cands[0];
        else if (origIdx >= 0 && origIdx < cands.Count) { sel = cands[origIdx]; how = "ordinal(" + origIdx + "/" + cands.Count + ")"; }
        if (sel == null) { Log("AMBIG", kind, origTok, Hex(cleanDecl.MetadataToken.ToUInt32()), origName, name, cands.Count + " candidates"); return; }
        ApplyRename(sel, cleanDecl, name, kind, origTok, origName, how);
    }

    static void ApplyRename(IMemberDefinition sel, TypeDefinition cleanDecl, string name,
        string kind, string origTok, string origName, string how)
    {
        uint ctk = sel.MetadataToken.ToUInt32();
        if (_doneClean.Contains(ctk)) { Log("SKIP-DONE", kind, origTok, Hex(ctk), sel.Name, name); return; }
        if (sel.Name == name) { Log("OK-SAME", kind, origTok, Hex(ctk), sel.Name, name, how); _doneClean.Add(ctk); return; }

        bool taken = cleanDecl.Methods.Cast<IMemberDefinition>()
            .Concat(cleanDecl.Fields.Cast<IMemberDefinition>())
            .Concat(cleanDecl.Properties.Cast<IMemberDefinition>())
            .Concat(cleanDecl.Events.Cast<IMemberDefinition>())
            .Any(m => !ReferenceEquals(m, sel) && m.Name == name);
        string final = name;
        if (taken) final = name + "_" + ctk.ToString("X");

        string oldN = sel.Name;
        sel.Name = final;
        _doneClean.Add(ctk);
        Log(taken ? "OK-COLL" : "OK", kind, origTok, Hex(ctk), oldN, final, how == "unique" ? "" : how);
    }

    static void Usage()
    {
        Console.WriteLine("FoNNamer map    <origReadableTree> <cleanTree> <outTypemap.tsv>");
        Console.WriteLine("FoNNamer rename <origExe> <cleanExe> <typemap.tsv> <membermap.tsv> <anchors.tsv> <outExe> <log.tsv>");
    }
}
