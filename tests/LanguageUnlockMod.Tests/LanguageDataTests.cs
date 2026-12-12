using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace LanguageUnlockMod.Tests
{
    public class LanguageDataTests
    {
        [Theory]
        [InlineData(LanguageType.SimplifiedChinese, false)]
        [InlineData(LanguageType.English, true)]
        [InlineData(LanguageType.Japanese, true)]
        [InlineData(LanguageType.TraditionalChinese, true)]
        public void ShippedXmlDoesNotRequirePack(LanguageType language, bool hasPack)
        {
            var data = new LanguageData(AppContext.BaseDirectory);
            Assert.True(data.HasXml(language));
            Assert.Equal(hasPack, data.HasPack(language));
            string xml = data.GetXml(language, out string error);
            Assert.Null(error);
            Assert.NotEmpty(XDocument.Parse(xml).Root.Elements("string"));
            if (hasPack) Assert.Equal(language, data.GetPack(language, out _).Language);
        }

        [Fact]
        public void SimplifiedHasNoBomOrDuplicateKeys()
        {
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "data", "zh.xml"));
            Assert.Equal((byte)'<', bytes[0]);
            var keys = XDocument.Load(new MemoryStream(bytes)).Root.Elements("string")
                .Select(element => element.Attribute("name").Value).ToList();
            Assert.Equal(1630, keys.Count);
            Assert.Equal(keys.Count, keys.Distinct().Count());
        }
    }
}
