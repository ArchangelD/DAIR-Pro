namespace DAIRPro;
// Original author listening contours, copied without changing the saved gain or width.
internal static class AuthorPresets
{
 internal const string Category="Авторские";
 internal static Dictionary<string,EqualizerPreset> All()=>new()
 {
  ["Lobachev (Drive)"] = new(){Mode="graphic",Bands=[3,2.709008251149967,3,-1,-3,-5,-5,-3,-2,1,1,1,0,2,1,3,5,3],ParametricBands=[new(){Frequency=60},new(){Frequency=150},new(){Frequency=500},new(){Frequency=1500},new(){Frequency=5000},new(){Frequency=10000}],Preamp=0,AutoHeadroom=false,StereoWidth=1.25},
  ["Lobachev (Foobar 2000 POP)"] = new(){Mode="graphic",Bands=[1.5612034866030635,1.1339514238155743,1.2817561883624893,0,-2,-4,-4,-6,-3,1,0,0,2,1,2,4,3.997691109878121,2.5635123767249404],ParametricBands=[new(){Frequency=60},new(){Frequency=150},new(){Frequency=500},new(){Frequency=1500},new(){Frequency=5000},new(){Frequency=10000}],Preamp=0,AutoHeadroom=false,StereoWidth=1.25},
 };
 internal static bool Contains(string name)=>name is "Lobachev (Drive)" or "Lobachev (Foobar 2000 POP)";
}
