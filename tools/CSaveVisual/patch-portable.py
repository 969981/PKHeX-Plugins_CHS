from pathlib import Path
def edit(name, f):
    p=Path('headless/Report')/name
    s=p.read_text(encoding='utf-8-sig')
    p.write_text(f(s),encoding='utf-8')
def req(s,a,b):
    if a not in s: raise RuntimeError('missing patch anchor: '+a)
    return s.replace(a,b)
def cache(s):
    start=s.index('internal ReportResourceCache() : this(')
    end=s.index('{ }',start)+3
    return s[:start]+'internal ReportResourceCache() : this(_ => null, _ => null) { }'+s[end:]
edit('ReportResourceCache.cs',cache)
edit('PokemonReportEntry.cs',lambda s:req(s,'public ushort Species { get; set; }','public ushort Species { get; set; }\n    public string PortableSprite {get;set;} = "";\n    public int PortableItem {get;set;}\n    public string IVStatus {get;set;} = "";'))
def entry(s):
    return req(s,'var entry = collector.CollectPokemonData(pk, sav, boxIndex, slotIndex, legality, collectionPlan, resources);', '''var entry = collector.CollectPokemonData(pk, sav, boxIndex, slotIndex, legality, collectionPlan);
        var argument=pk is IFormArgument fa && pk.Species==869 ? fa.FormArgument : 0;
        entry.PortableSprite=PortableAssets.Require($"sprite/{pk.Context}_{pk.Species}_{pk.Form}_{pk.Gender}_{argument}_{ShinyExtensions.GetType(pk)}");
        entry.PortableItem=pk.SpriteItem;
        int[] raw=[pk.IV_HP,pk.IV_ATK,pk.IV_DEF,pk.IV_SPA,pk.IV_SPD,pk.IV_SPE];
        var ht=pk is (PK7 or PB7 or PK8 or PB8 or PK9 or PA9) ? pk as IHyperTrain : null;
        bool[] trained=ht is null?[false,false,false,false,false,false]:[ht.HT_HP,ht.HT_ATK,ht.HT_DEF,ht.HT_SPA,ht.HT_SPD,ht.HT_SPE];
        int[] effective=raw.Select((v,i)=>trained[i]?31:v).ToArray();
        string[] labels=["HP","攻击","防御","特攻","特防","速度"];
        var state=raw.All(v=>v==31)?"真实6V":effective.All(v=>v==31)?"极限特训等效6V":"未达6V";
        entry.IVStatus=$"{state} | 原始IV {string.Join("/",raw)} | 有效IV {string.Join("/",effective)} | 极限特训: {(trained.Any(v=>v)?string.Join("/",labels.Where((_,i)=>trained[i])):"无")}";'''.replace('legality, collectionPlan);','legality, collectionPlan);'))
# Actual collector has no resources parameter; preserve original signature.
def entry2(s):
    a='var entry = collector.CollectPokemonData(pk, sav, boxIndex, slotIndex, legality, collectionPlan);'
    b='var entry = collector.CollectPokemonData(pk, sav, boxIndex, slotIndex, legality, collectionPlan, resources);'
    if a in s: s=s.replace(a,b)
    return entry(s)
edit('BoxReportGenerator.cs',entry2)
def quest(s):
    s=req(s,'_options.IncludeSprite && entry.SpriteImage != null','_options.IncludeSprite && !string.IsNullOrEmpty(entry.PortableSprite)')
    s=req(s,'images.GetOrAdd(entry.SpriteImage)','images.GetOrAdd(entry.PortableSprite)')
    s=req(s,'ComposeQuestAdvancedInfo(col, entry);','col.Item().Text(entry.IVStatus).FontSize(9).Bold().FontColor(Colors.Blue.Darken2);\n            ComposeQuestAdvancedInfo(col, entry);')
    for prop,key in [('Type1Icon','type/{entry.Type1}'),('Type2Icon','type/{entry.Type2}'),('HeldItemIcon','item/{entry.PortableItem}'),('BallIcon','ball/{entry.BallId}')]:
        expr='PortableAssets.Find($"'+key+'")'
        s=req(s,'entry.'+prop+' != null',expr+' != null')
        s=req(s,'images.GetOrAdd(entry.'+prop+')','images.GetOrAdd('+expr+'!)')
    s=req(s,'if (ribbon.Icon == null)\n                        return null;\n\n                    return images.GetOrAdd(ribbon.Icon);','var asset=PortableAssets.Find($"ribbon/{(int)ribbon.Index}");\n                    return asset is null ? null : images.GetOrAdd(asset);')
    return s
edit('BoxReportGenerator.QuestPDF.cs',quest)
edit('QuestPdfImageCache.cs',lambda s:req(s,'internal PdfImage GetOrAdd(DrawingImage image)','private readonly Dictionary<string,PdfImage> portable=new();\n    internal PdfImage GetOrAdd(string path) { if (!portable.TryGetValue(path,out var image)) portable.Add(path,image=PdfImage.FromBinaryData(System.IO.File.ReadAllBytes(path))); return image; }\n    internal PdfImage GetOrAdd(DrawingImage image)'))
Path('headless/Report/PortableAssets.cs').write_text('''using System;
using System.IO;
namespace AutoModPlugins.GUI;
internal static class PortableAssets{
 internal static string Root=Environment.GetEnvironmentVariable("CSAVE_ASSETS")??throw new InvalidOperationException("CSAVE_ASSETS not configured");
 internal static string? Find(string key){var p=Path.Combine(Root,key+".png");return File.Exists(p)?p:null;}
 internal static string Require(string key)=>Find(key)??throw new FileNotFoundException("Missing visual asset: "+key);
}
''')
