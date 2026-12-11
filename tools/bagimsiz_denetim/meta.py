"""Bir .NET derlemesinin derleme başvurularını ve P/Invoke çağrılarını listeler (bağımsız denetim)."""
import sys, dnfile
pe = dnfile.dnPE(sys.argv[1])
t = pe.net.mdtables
print("BAŞVURULAR:", ", ".join(sorted(str(r.Name) for r in t.AssemblyRef.rows)))
imp = []
mods = [str(r.Name) for r in t.ModuleRef.rows] if t.ModuleRef else []
if t.ImplMap:
    for r in t.ImplMap.rows:
        imp.append(f"{r.ImportScope.row.Name}!{r.ImportName}")
print("P/INVOKE:", ", ".join(sorted(set(imp))))
