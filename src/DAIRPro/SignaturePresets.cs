namespace DAIRPro;

// Original listening contours, not correction curves for specific headphones or rooms.
// Graphic profiles use the selected 18-band engine (FIR when enabled); parametric profiles use biquads.
internal static class SignaturePresets
{
 internal const string HiFi="Signature · Hi-Fi",Atmosphere="Signature · Atmosphere",Energy="Signature · Energy";
 internal static readonly string[] Categories=[HiFi,Atmosphere,Energy];
 static ParametricBand Band(string type,double hz,double gain,double q=.707)=>new(){Type=type,Frequency=hz,Gain=gain,Q=q};
 static EqualizerPreset Fir(string ru,string en,double[] bands,double width=1)=>new(){Mode="graphic",Bands=bands,Preamp=-1,AutoHeadroom=true,StereoWidth=width,Source="DAIR Signature",Description=Localizer.Phrase(ru,en)};
 static EqualizerPreset Peq(string ru,string en,double width,params ParametricBand[] bands)=>new(){Mode="parametric",ParametricBands=bands.ToList(),Preamp=-1,AutoHeadroom=true,StereoWidth=width,Source="DAIR Signature",Description=Localizer.Phrase(ru,en)};
 static readonly (string Name,string Category,Func<EqualizerPreset> Build)[] Definitions=[
 ("Reference",HiFi,()=>Fir("Почти нейтральная кривая, чуть плотнее низ и мягче зона присутствия. Для спокойного сравнения записей.","Near-neutral contour, slightly fuller lows and gentler presence. For relaxed comparisons.",[.6,.5,.3,.1,0,0,0,0,0,0,0,-.2,-.4,-.3,0,.2,.3,.2])),
 ("Velvet",HiFi,()=>Peq("Сглаживает резкость и песок, сохраняя голос и тело инструментов.","Softens glare and grain while retaining vocals and instrument body.",1,Band("LSC",100,.8),Band("PK",320,-.5,.9),Band("PK",4700,-2.3,1.3),Band("HSC",8200,-1.7))),
 ("Detail",HiFi,()=>Peq("Убирает лёгкую мутность, добавляет разборчивость и тонкую верхнюю фактуру.","Reduces mild muddiness and adds articulation and delicate upper texture.",1,Band("PK",240,-1.4,.85),Band("PK",1800,.9,.9),Band("PK",3400,1.2,1.1),Band("HSC",10500,.9))),
 ("Analog",HiFi,()=>Fir("Тёплый телесный звук, плавное ослабление верхов без имитации ламповых искажений.","Warm body and a gentle upper roll-off without emulating tube distortion.",[.8,1,1.3,1.2,.9,.6,.3,.1,0,0,-.2,-.5,-.7,-1,-1.3,-1.7,-2,-2.2])),
 ("Airspace",Atmosphere,()=>Peq("Лёгкая воздушность для ambient, мягкий низ, чуть шире существующая стереосцена.","Light ambient air, soft lows and slightly wider existing stereo image.",1.08,Band("LSC",85,.9),Band("PK",350,-1.1,.85),Band("PK",2700,-.8,1),Band("HSC",9500,1.8))),
 ("Deep Space",Atmosphere,()=>Peq("Мягкое усиление суббаса ниже 70 Гц, меньше гула и немного шире сцена.","Gentle sub-bass lift below 70 Hz, reduced muddiness and slightly wider image.",1.08,Band("LSC",65,2.7),Band("PK",210,-1.5,.9),Band("PK",2500,-.7,.85),Band("HSC",11000,.7))),
 ("Nightfall",Atmosphere,()=>Peq("Для долгого вечернего прослушивания: меньше тяжёлого баса и утомительной яркости.","For long evening listening: less heavy bass and fatiguing brightness.",1,Band("LSC",95,-1.5),Band("PK",1000,.7,.8),Band("PK",4000,-1.4,1.1),Band("HSC",8500,-2.2))),
 ("Cinematic",Atmosphere,()=>Fir("Масштаб саундтреков: плотный низ, свободная середина и умеренное расширение исходной сцены.","Score-friendly scale: solid lows, open mids and modest expansion of the existing image.",[2.2,2,1.5,.7,-.2,-.7,-.9,-.6,-.3,0,.2,.4,.5,.2,.5,.9,.8,.4],1.10)),
 ("Pulse",Energy,()=>Peq("Упругий электронный низ, чище нижняя середина, умеренно открытые высокие.","Firm electronic bass, clearer low mids and moderately open highs.",1,Band("LSC",75,2.8),Band("PK",145,.8,1.2),Band("PK",280,-1.7,.9),Band("PK",3100,.7,1),Band("HSC",9900,.8))),
 ("Impact",Energy,()=>Fir("Акцент на ударе в области 77–156 Гц и атаке ударных без чрезмерного суббаса.","Emphasizes 77–156 Hz punch and drum attack without excessive sub-bass.",[.7,2.3,2.7,1.6,.1,-.8,-1,-.5,0,.3,.7,1.1,1.5,1.2,.5,0,-.2,-.3])),
 ("Vocal Focus",Energy,()=>Peq("Убирает лишний низ, выдвигает голос и смягчает сибилянты.","Reduces excess lows, brings voices forward and softens sibilants.",1,Band("LSC",110,-1),Band("PK",300,-1.2,1),Band("PK",1650,1.6,.9),Band("PK",3000,1.2,1.1),Band("PK",6900,-1.4,1.5))),
 ("Pop Balance",Energy,()=>Fir("Умеренный драйв для поп-музыки: бас и разборчивость вокала без агрессивного верха.","Moderate pop drive with bass and vocal clarity but no aggressive treble.",[1.9,2,1.5,.5,-.5,-.6,-.4,-.2,0,.3,.8,1.2,1,.6,.4,.6,.5,.2]))
 ];
 internal static string? CategoryFor(Preferences p,string name)=>AuthorPresets.Contains(name)?AuthorPresets.Category:p.EqualizerPresets.ContainsKey(name)?null:Definitions.Where(d=>"Signature · "+d.Name==name).Select(d=>d.Category).FirstOrDefault();
 internal static IEnumerable<KeyValuePair<string,EqualizerPreset>> All()=>Definitions.Select(d=>new KeyValuePair<string,EqualizerPreset>("Signature · "+d.Name,d.Build()));
}