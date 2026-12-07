using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoModPlugins.GUI;
using PKHeX.Core;
using Xunit;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using ReadablePdf = UglyToad.PdfPig.PdfDocument;

namespace AutoModTests;

public class TrainerReportTests
{
    static TrainerReportTests() => TestUtil.InitializePKHeXEnvironment();

    [Fact]
    public void NativeCurrencyUsesDistinctGameSemantics()
    {
        var strings = GameInfo.GetStrings("en");
        var sw = new SAV8SWSH { Money = 123456 };
        sw.Misc.BP = 321;
        sw.MyStatus.Watt = 7654;
        var rows = TrainerReportSnapshot.Capture(sw, strings, true, false);
        Assert.Equal(new TrainerCurrencyRow[] { new("money",123456),new("battle",321),new("watts",7654) }, rows.Currency.ToArray());
        Assert.Empty(rows.Inventory);
        var bd = new SAV8BS { Money = 654321 };
        bd.BattleTower.BP = 432;
        Assert.Equal(new TrainerCurrencyRow[] { new("money",654321),new("battle",432) }, TrainerReportSnapshot.Capture(bd, strings, true, false).Currency.ToArray());
        var sv = new SAV9SV();
        Assert.Empty(TrainerReportSnapshot.Capture(sv, strings, true, false).Currency);
        sv.Blocks.GetBlock(SaveBlockAccessor9SV.KMoney).ChangeStoredType(SCTypeCode.UInt32);
        sv.Blocks.GetBlock(SaveBlockAccessor9SV.KLeaguePoints).ChangeStoredType(SCTypeCode.UInt32);
        sv.Money = 234567;
        sv.LeaguePoints = 9876;
        var svRows = TrainerReportSnapshot.Capture(sv, strings, true, false).Currency;
        Assert.Contains(new TrainerCurrencyRow("league",9876),svRows);
        Assert.DoesNotContain(svRows, x=>x.Key=="battle");
        Assert.Empty(TrainerReportSnapshot.Capture(sv,strings,false,false).Currency);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void PdfTrainerSectionsIndependentOfSummaryAndPublishedOnce(int volumeLimit)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var sav = new SAV8SWSH { Money = 123456 };
            sav.Misc.BP = 321;
            sav.MyStatus.Watt = 7654;
            var pk = new PK8 { Species = 25, Version = GameVersion.SW, Language = 2 };
            var options = new BoxReportOptions { LanguageId=2, IncludeSummary=false,
                IncludeTrainerCurrency=true, IncludeTrainerInventory=true, IncludeSprite=false,
                IncludeBasicInfo=false, IncludeRibbons=false, IncludeLegalityReport=false,
                PdfVolumeEntryLimit=volumeLimit };
            var report = new BoxReportGenerator(options,dir.FullName).GenerateReport(new List<PKM>{pk,pk.Clone()},sav);
            Assert.Equal(2, report.ProcessedCount);
            Assert.Equal(volumeLimit==0?1:3,report.GeneratedFiles.Count);
            var all=string.Join("\n",report.GeneratedFiles.Select(path=>{
                using var pdf=ReadablePdf.Open(path);
                return string.Join("\n",pdf.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
            }));
            var normalized=System.Text.RegularExpressions.Regex.Replace(all,@"\s+","");
            Assert.Contains("Trainercurrencies(wholesave)",normalized);
            Assert.Contains("Trainerinventory(wholesave)",normalized);
            Assert.Contains("123,456",normalized);
            Assert.Contains("BattlePoints(BP):321",normalized);
            Assert.Equal(1,System.Text.RegularExpressions.Regex.Matches(normalized,"Trainercurrencies").Count);
            Assert.Equal(123456u,sav.Money);
            options.IncludeTrainerCurrency=false;
            options.IncludeTrainerInventory=false;
            var other=new BoxReportGenerator(options,Path.Combine(dir.FullName,"disabled")).GenerateReport(new List<PKM>{pk},sav);
            foreach(var path in other.GeneratedFiles){
                using var pdf=ReadablePdf.Open(path);
                Assert.DoesNotContain("Trainer currencies",string.Join("\n",pdf.GetPages().Select(page => ContentOrderTextExtractor.GetText(page))));
            }
        }
        finally { dir.Delete(true); }
    }
}
