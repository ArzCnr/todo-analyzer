#:package Microsoft.Data.Sqlite@9.0.0
using Microsoft.Data.Sqlite;
using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var c = new SqliteConnection($"Data Source={args[0]};Mode=ReadOnly");
c.Open();
var cmd = c.CreateCommand(); cmd.CommandText = """
SELECT q.ProjectFolder, q.ItemType, q.CommentText, q.Category, q.Priority, l.Category, l.Priority
FROM LlmEvaluations q JOIN LlmEvaluations l
  ON l.ProjectFolder=q.ProjectFolder AND l.ItemId=q.ItemId AND l.Model='llama3.1:latest'
WHERE q.Model='qwen2.5-coder:7b' AND q.PromptVersion='v2'
  AND l.PromptVersion='v2' AND q.Success=1 AND l.Success=1
""";
var rows = new List<(string P,string T,bool Empty,string QC,string QP,string LC,string LP)>();
using (var r = cmd.ExecuteReader()) while (r.Read())
  rows.Add((r.GetString(0), r.GetString(1), string.IsNullOrWhiteSpace(r.GetString(2)), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6)));

string[] cats = {"Maintainability","Bug","Feature","Performance","Security","Data Integrity"};
string[] pris = {"Low","Medium","High","Critical"};

// w(i,j): agreement weight. nominal: 1 if i==j; linear: 1-|i-j|/(k-1); quadratic: 1-((i-j)/(k-1))^2
double Kappa(IList<(int a,int b)> d, int k, string mode, out double po, out double pe) {
  double n = d.Count; var m = new double[k,k]; var ra = new double[k]; var rb = new double[k];
  foreach (var (a,b) in d) { m[a,b]++; ra[a]++; rb[b]++; }
  po = 0; pe = 0;
  for (int i=0;i<k;i++) for (int j=0;j<k;j++) {
    double w = mode=="nom" ? (i==j?1:0) : mode=="lin" ? 1.0-Math.Abs(i-j)/(double)(k-1) : 1.0-Math.Pow((i-j)/(double)(k-1),2);
    po += w*m[i,j]/n; pe += w*(ra[i]/n)*(rb[j]/n);
  }
  return (po-pe)/(1-pe);
}
(double lo,double hi) Boot(IList<(int a,int b)> d, int k, string mode) {
  var rnd = new Random(42); var ks = new List<double>();
  for (int t=0;t<2000;t++) { var s = new List<(int,int)>(d.Count); for (int i=0;i<d.Count;i++) s.Add(d[rnd.Next(d.Count)]); ks.Add(Kappa(s,k,mode,out _,out _)); }
  ks.Sort(); return (ks[49], ks[1949]);
}
double KMax(IList<(int a,int b)> d, int k) { // max possible nominal kappa given marginals
  double n=d.Count; var ra=new double[k]; var rb=new double[k]; foreach(var (a,b) in d){ra[a]++;rb[b]++;}
  double pe=0, pm=0; for(int i=0;i<k;i++){pe+=ra[i]/n*rb[i]/n; pm+=Math.Min(ra[i],rb[i])/n;} return (pm-pe)/(1-pe);
}
string Lk(double x) => x<0?"zayıf (poor)":x<=0.20?"çok zayıf (slight)":x<=0.40?"zayıf-orta (fair)":x<=0.60?"orta (moderate)":x<=0.80?"önemli (substantial)":"neredeyse tam (almost perfect)";

void Report(string title, IList<(string P,string T,bool Empty,string QC,string QP,string LC,string LP)> rs) {
  var dc = rs.Select(x=>(Array.IndexOf(cats,x.QC),Array.IndexOf(cats,x.LC))).ToList();
  var dp = rs.Select(x=>(Array.IndexOf(pris,x.QP),Array.IndexOf(pris,x.LP))).ToList();
  Console.WriteLine($"\n=== {title} (n={rs.Count}) ===");
  var kc = Kappa(dc,6,"nom",out var po,out var pe); var (l,h)=Boot(dc,6,"nom");
  Console.WriteLine($"KATEGORI  Cohen kappa={kc:F3} [{l:F3},{h:F3}] po={po:F3} pe={pe:F3} kmax={KMax(dc,6):F3} PABAK={(6*po-1)/5:F3}  -> {Lk(kc)}");
  foreach (var mode in new[]{"nom","lin","quad"}) {
    var kp = Kappa(dp,4,mode,out var po2,out var pe2); var (l2,h2)=Boot(dp,4,mode);
    Console.WriteLine($"ONCELIK {mode,-4} kappa={kp:F3} [{l2:F3},{h2:F3}] po={po2:F3} pe={pe2:F3} -> {Lk(kp)}" + (mode=="nom"?$" kmax={KMax(dp,4):F3}":""));
  }
}
Report("TUMU", rows);
Report("BOS YORUMLAR HARIC", rows.Where(x=>!x.Empty).ToList());
Report("SADECE BOS YORUMLAR", rows.Where(x=>x.Empty).ToList());
Report("SADECE TODO", rows.Where(x=>x.T=="TODO").ToList());

Console.WriteLine("\n=== KATEGORI BAZINDA (bire-karsi-digerleri) ===");
foreach (var (cat,i) in cats.Select((x,i)=>(x,i))) {
  var d = rows.Select(x=>(x.QC==cat?1:0, x.LC==cat?1:0)).ToList();
  int both=d.Count(x=>x.Item1==1&&x.Item2==1), qo=d.Count(x=>x.Item1==1&&x.Item2==0), lo2=d.Count(x=>x.Item1==0&&x.Item2==1);
  double ps = 2.0*both/(2*both+qo+lo2);
  Console.WriteLine($"{cat,-15} kappa={Kappa(d,2,"nom",out _,out _):F3} ikisi={both} sadeceQwen={qo} sadeceLlama={lo2} pozitifUyum={ps:F3}");
}
Console.WriteLine("\n=== PROJE BAZINDA ===");
var pk = new List<(string,int,double,double,double,double)>();
foreach (var g in rows.GroupBy(x=>x.P).OrderBy(g=>g.Key)) {
  var dc = g.Select(x=>(Array.IndexOf(cats,x.QC),Array.IndexOf(cats,x.LC))).ToList();
  var dp = g.Select(x=>(Array.IndexOf(pris,x.QP),Array.IndexOf(pris,x.LP))).ToList();
  var a = Kappa(dc,6,"nom",out var poc,out _); var b = Kappa(dp,4,"quad",out var pop,out _);
  pk.Add((g.Key,g.Count(),a,poc,b,pop));
  Console.WriteLine($"{g.Key,-40} n={g.Count(),3} katK={a,7:F3} katUyum={poc:F2} oncQK={b,7:F3} oncUyum={pop:F2}");
}
double Med(IEnumerable<double> v){var s=v.Where(x=>!double.IsNaN(x)).OrderBy(x=>x).ToList(); return s.Count%2==1?s[s.Count/2]:(s[s.Count/2-1]+s[s.Count/2])/2;}
Console.WriteLine($"Medyan katK={Med(pk.Select(x=>x.Item3)):F3} min={pk.Where(x=>!double.IsNaN(x.Item3)).Min(x=>x.Item3):F3} max={pk.Max(x=>x.Item3):F3}; medyan oncQK={Med(pk.Select(x=>x.Item5)):F3} min={pk.Where(x=>!double.IsNaN(x.Item5)).Min(x=>x.Item5):F3} max={pk.Where(x=>!double.IsNaN(x.Item5)).Max(x=>x.Item5):F3}");
