using System.Collections.Generic;
using System.IO;
using AutoModPlugins.GUI;
using PKHeX.Core;
using Xunit;

namespace pkNX.Tests
{
    public class BoxReportGeneratorTests
    {
        [Fact]
        public void TestBoxReportOptionsDefaults()
        {
            var options = new BoxReportOptions();
            Assert.True(options.IncludeBasicInfo);
            Assert.True(options.ExportMarkdown);
            Assert.Equal(9, options.LanguageId);
        }

        [Fact]
        public void TestPokemonReportEntryStructure()
        {
            var entry = new PokemonReportEntry
            {
                Species = 25,
                SpeciesName = "Pikachu",
                Nickname = "Pika",
                Level = 100
            };

            Assert.Equal("Pikachu", entry.SpeciesName);
            Assert.Equal("Pika", entry.Nickname);
            Assert.Equal(100, entry.Level);
        }

        [Fact]
        public void TestBoxReportResultStructure()
        {
            var result = new BoxReportResult();
            result.ProcessedCount = 10;
            result.GeneratedFiles.Add("test.md");

            Assert.Equal(10, result.ProcessedCount);
            Assert.Single(result.GeneratedFiles);
            Assert.Equal("test.md", result.GeneratedFiles[0]);
        }
    }
}
