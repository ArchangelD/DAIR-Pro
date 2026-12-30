using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Threading;
namespace DAIRPro;
internal sealed class MusicSearch
{
 readonly List<Func<Track,bool>> terms=[];
 internal bool RelativeDate{get;private set;}
 internal static MusicSearch Parse(string text,DateTimeOffset? clock=null)
 {
  var result=new MusicSearch();
  foreach(Match match in Regex.Matches(text,"(?<field>added|добавлено|bits|rate|year|artist|album|title|format|genre|quality|жанр|год|частота|разрядность|исполнитель|альбом|название|формат|качество):(?<value>\"[^\"]*\"|[^\\s]+)|(?<plain>\"[^\"]*\"|[^\\s]+)",RegexOptions.IgnoreCase))
  {
   string field=match.Groups["field"].Value.ToLowerInvariant(),value=(field.Length>0?match.Groups["value"].Value:match.Groups["plain"].Value).Trim('"');if(value.Length==0)continue;
   field=field switch{"жанр"=>"genre","год"=>"year","частота"=>"rate","разрядность"=>"bits","исполнитель"=>"artist","альбом"=>"album","название"=>"title","формат"=>"format","качество"=>"quality",_=>field};
   var resolution=Regex.Match(value,@"^(?<bits>\d{1,2})/(?<rate>\d+(?:[.,]\d+)?)(?:k|khz|кгц)?$",RegexOptions.IgnoreCase);
   if(field=="quality" || field.Length==0 && resolution.Success)
   {
    if(!resolution.Success){result.terms.Add(_=>false);continue;}
    int bits=int.Parse(resolution.Groups["bits"].Value);double rate=double.Parse(resolution.Groups["rate"].Value.Replace(',','.'),CultureInfo.InvariantCulture);if(rate<1000)rate*=1000;
    result.terms.Add(t=>bits>0 && bits<=64 && rate>0 && double.IsFinite(rate) && t.Bits==bits && t.SampleRate==rate);continue;
   }
   if(field is "added" or "добавлено")
   {
    var days=Regex.Match(value,@"^(\d{1,4})(?:d|д)$",RegexOptions.IgnoreCase);
    if(days.Success && int.TryParse(days.Groups[1].Value,out int count) && count>0)
    {result.RelativeDate=true;var since=(clock??DateTimeOffset.UtcNow).AddDays(-count);result.terms.Add(t=>t.AddedUtc is {} stamp && stamp>=since);}
    else if(DateTimeOffset.TryParse(value.TrimStart('>','='),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var date))result.terms.Add(t=>t.AddedUtc is {} stamp && stamp>=date);
    else result.terms.Add(_=>false);
   }
   else if(field is "bits" or "rate" or "year")
   {
    string op="=";foreach(string candidate in new[]{">=","<=",">","<","="})if(value.StartsWith(candidate)){op=candidate;value=value[candidate.Length..];break;}
    double scale=field=="rate" && value.EndsWith("k",StringComparison.OrdinalIgnoreCase)?1000:1;if(scale==1000)value=value[..^1];
    if(!double.TryParse(value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double number) || !double.IsFinite(number*scale) || number<0){result.terms.Add(_=>false);continue;}number*=scale;
    result.terms.Add(t=>{double actual=field=="bits"?t.Bits:field=="rate"?t.SampleRate:t.Year;return actual>0 && op switch {">="=>actual>=number,"<="=>actual<=number,">"=>actual>number,"<"=>actual<number,_=>actual==number};});
   }
   else
   {
    var variants=KeyboardVariants(value);bool Has(string text)=>variants.Any(v=>text.Contains(v,StringComparison.OrdinalIgnoreCase));
    result.terms.Add(t=>field switch{"artist"=>Has(t.Artist) || Has(t.AlbumArtist),"album"=>Has(t.Album),"title"=>Has(t.Title),"format"=>Has(t.Format),"genre"=>Has(t.Genre),_=>Has(t.Title) || Has(t.Artist) || Has(t.AlbumArtist) || Has(t.Album) || Has(t.Genre) || Has(t.Path)});
   }
  }
  return result;
 }
 internal static string[] KeyboardVariants(string value)
 {
  const string latin="qwertyuiop[]asdfghjkl;'zxcvbnm,./`",cyrillic="йцукенгшщзхъфывапролджэячсмитьбю.ё";
  string Convert(string input,string from,string to){var chars=input.ToCharArray();for(int i=0;i<chars.Length;i++){int index=from.IndexOf(char.ToLowerInvariant(chars[i]));if(index>=0)chars[i]=char.IsUpper(chars[i])?char.ToUpperInvariant(to[index]):to[index];}return new string(chars);}
  var result=new List<string>{value};if(value.Any(c=>c is >= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё'))result.Add(Convert(value,cyrillic,latin));if(value.Any(c=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))result.Add(Convert(value,latin,cyrillic));return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 }
 internal bool Matches(Track track)=>terms.All(term=>term(track));
}
public partial class MainWindow
{
 readonly DispatcherTimer searchTimer=new(){Interval=TimeSpan.FromMilliseconds(160)};
 MusicSearch musicSearch=MusicSearch.Parse("");internal int SearchRefreshes{get;private set;}
 void InitializeMusicSearch()
 {
  searchTimer.Tick+=(_,_)=>ApplySearch();
  SearchBox.MaxLength=1024;SearchBox.ToolTip="Поиск: название / исполнитель / альбом / жанр\nПримеры: жанр:ambient 24/192 год:2025\ngenre:\"Modern Classical\" rate:>=96k bits:>=24 artist:\"Diana Krall\"\nРусские и английские названия фильтров · Enter — применить сразу";
  SearchBox.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplySearch();e.Handled=true;}else if(e.Key==Key.Escape){SearchBox.Clear();e.Handled=true;}};
 }
 void ApplySearch()
 {
  searchTimer.Stop();if(waveVisible){RefreshWave();return;}if(historyVisible){RefreshHistoryRows();return;}musicSearch=MusicSearch.Parse(SearchBox.Text.Trim());SearchRefreshes++;view?.Refresh();if(view is not null)UpdateCounts();
 }
}
