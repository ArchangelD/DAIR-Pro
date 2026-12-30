using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;
namespace DAIRPro;

internal sealed partial record LyricSheet
{
 static readonly Regex WordStamp=new(@"<(\d{1,4}:[0-5]\d(?:[.:]\d{1,3})?)>",RegexOptions.CultureInvariant);
 static (string Text,double? End,LyricCue[] Cues) ParseWordLrc(string line,double offset)
 {
  var content=new StringBuilder();var cues=new List<LyricCue>();int cursor=0;double? at=null;
  foreach(Match stamp in WordStamp.Matches(line)){
   int length=stamp.Index-cursor;
   double? next=Clock(stamp.Groups[1].Value);
   if(at is double start&&length>0)cues.Add(new(content.Length,start,next is double end?Math.Max(0,end+offset):null,length));
   content.Append(line.AsSpan(cursor,length));
   at=next is double time?Math.Max(0,time+offset):null;
   cursor=stamp.Index+stamp.Length;
  }
  if(cursor<line.Length){
   if(at is double start)cues.Add(new(content.Length,start,null,line.Length-cursor));
   content.Append(line.AsSpan(cursor));at=null;
  }
  return (content.ToString(),at,cues.ToArray());
 }
 internal static LyricSheet? ParseLyricsfile(string raw)
 {
  if(raw.Length==0||raw.Length>Limit)return null;
  try{
   var parser=new Parser(new StringReader(raw));int depth=0,events=0;
   while(parser.MoveNext()){
    if(++events>30000||parser.Current is AnchorAlias)return null;
    if(parser.Current is MappingStart or SequenceStart){if(++depth>24)return null;}
    else if(parser.Current is MappingEnd or SequenceEnd)depth--;
   }
   var yaml=new YamlStream();yaml.Load(new StringReader(raw));
   if(yaml.Documents.Count!=1||yaml.Documents[0].RootNode is not YamlMappingNode root||Field(root,"lines") is not YamlSequenceNode lines)return null;
   XNamespace ns="http://www.w3.org/ns/ttml";
   var div=new XElement(ns+"div");bool hasWords=false;
   foreach(var item in lines.Children.Take(2000)){
    if(item is not YamlMappingNode line||Number(line,"start_ms") is not long start)continue;
    string? lineText=Scalar(line,"text");
    var p=new XElement(ns+"p",new XAttribute("begin",StampMs(start)));
    if(Number(line,"end_ms") is long end&&end>start)p.Add(new XAttribute("end",StampMs(end)));
    if(Field(line,"words") is YamlSequenceNode wordNodes && !string.IsNullOrWhiteSpace(lineText)){
     int offset=0;long last=start-1;bool valid=true;
     foreach(var w in wordNodes.Children.Take(300)){
      if(w is not YamlMappingNode word||Number(word,"start_ms") is not long at||at<last||Scalar(word,"text") is not {Length:>0} spoken){valid=false;break;}
      int index=lineText.IndexOf(spoken,offset,StringComparison.Ordinal);
      if(index<0){valid=false;break;}
      if(index>offset)p.Add(new XText(lineText[offset..index]));
      var span=new XElement(ns+"span",new XAttribute("begin",StampMs(at)),spoken);
      if(Number(word,"end_ms") is long until&&until>at)span.Add(new XAttribute("end",StampMs(until)));
      p.Add(span);last=at;offset=index+spoken.Length;
     }
     if(valid&&offset>0){hasWords=true;if(offset<lineText.Length)p.Add(new XText(lineText[offset..]));}
     else{p.RemoveNodes();p.Add(new XText(lineText));}
    }else if(!string.IsNullOrWhiteSpace(lineText))p.Add(new XText(lineText));
    if(p.Nodes().Any())div.Add(p);
   }
   if(!hasWords)return null;
   return ParseTtml(new XElement(ns+"tt",new XElement(ns+"body",div)).ToString(SaveOptions.DisableFormatting));
  }catch(YamlException){return null;}catch(ArgumentException){return null;}
 }
 static YamlNode? Field(YamlMappingNode node,string name)=>node.Children.TryGetValue(new YamlScalarNode(name),out var value)?value:null;
 static string? Scalar(YamlMappingNode node,string key)=>(Field(node,key) as YamlScalarNode)?.Value;
 static long? Number(YamlMappingNode node,string key)=>long.TryParse(Scalar(node,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out long n)&&n>=0&&n<=86_400_000?n:null;
 static string StampMs(long n)=>n.ToString(CultureInfo.InvariantCulture)+"ms";
}
