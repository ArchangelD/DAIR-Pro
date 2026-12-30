using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
namespace DAIRPro;

// AutoEq's Equalizer APO ParametricEQ text export. Reject unsupported directives
// atomically rather than loading only part of a headphone correction.
public static class AutoEqImport
{
 const string Number=@"[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?";
 static readonly Regex Preamp=new(@"^Preamp:\s*("+Number+@")\s+dB$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 static readonly Regex Filter=new(@"^Filter\s+(\d+):\s+(ON|OFF)\s+(PK|LSC|HSC)\s+Fc\s+("+Number+@")\s+Hz\s+Gain\s+("+Number+@")\s+dB\s+Q\s+("+Number+@")$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 public static EqualizerPreset Read(string path)
 {
  if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Файл пресета слишком большой.");
  return Parse(File.ReadAllText(path));
 }
 public static EqualizerPreset Parse(string text)
 {
  var result=new EqualizerPreset{Mode="parametric",Source="AutoEq",Description="Коррекция для модели наушников, указанной в названии файла. Используй с соответствующей моделью.",AutoHeadroom=true};
  var ids=new HashSet<int>();bool preamp=false;int lineNumber=0;
  foreach(var raw in text.Split('\n'))
  {
   lineNumber++;string line=raw.Trim().TrimStart('\uFEFF');int comment=line.IndexOf('#');if(comment>=0)line=line[..comment].Trim();if(line.Length==0)continue;
   var p=Preamp.Match(line);
   if(p.Success){if(preamp)throw Error(lineNumber,"предусиление указано дважды");result.Preamp=Value(p.Groups[1].Value,-20,0,lineNumber);preamp=true;continue;}
   var f=Filter.Match(line);
   if(!f.Success)throw Error(lineNumber,"нужен ParametricEQ.txt с фильтрами PK, LSC или HSC и параметром Q");
   if(!int.TryParse(f.Groups[1].Value,out int id) || id<1 || !ids.Add(id))throw Error(lineNumber,"некорректный или повторный номер фильтра");
   if(result.ParametricBands.Count>=12)throw Error(lineNumber,"поддерживается до 12 фильтров");
   result.ParametricBands.Add(new(){Enabled=f.Groups[2].Value.Equals("ON",StringComparison.OrdinalIgnoreCase),Type=f.Groups[3].Value.ToUpperInvariant(),Frequency=Value(f.Groups[4].Value,20,20000,lineNumber),Gain=Value(f.Groups[5].Value,-20,20,lineNumber),Q=Value(f.Groups[6].Value,.1,10,lineNumber)});
  }
  if(!preamp || result.ParametricBands.Count==0)throw new InvalidDataException("Нужен файл AutoEq ParametricEQ.txt: Preamp и от 1 до 12 фильтров. GraphicEQ.txt не поддерживается.");
  return result;
 }
 static double Value(string text,double min,double max,int line){if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<min||value>max)throw Error(line,$"значение должно быть от {min} до {max}");return value;}
 static InvalidDataException Error(int line,string reason)=>new($"Строка {line}: {reason}.");
}
