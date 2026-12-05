using System.Collections.Generic;
using CesiumLoader.SDK.UserInterface;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class FairyGuiHelperTests
    {
        [Fact]
        public void OfflineCalls_DegradeSafelyWithoutThrowing()
        {
            Assert.False(FairyGuiHelper.IsAvailable);
            Assert.Null(FairyGuiHelper.GetRoot());
            Assert.False(FairyGuiHelper.IsAnyTextInputFocused());
            Assert.Null(FairyGuiHelper.FindByPath("BattleMain/TopRight"));
            Assert.Null(FairyGuiHelper.TryCreateObject("Setting", "Setting_Com_InputField"));
            Assert.Null(FairyGuiHelper.TryCreateFirstAvailable("Setting|Setting_Com_InputField", "Chat|Chat_Com"));
            Assert.Null(FairyGuiHelper.InspectHovered());

            var snap = FairyGuiHelper.InspectTree();
            Assert.NotNull(snap);
            Assert.False(snap.Available);
            Assert.NotEmpty(snap.ToJson());
            Assert.Contains("FairyGUI:", snap.ToText());
        }

        [Fact]
        public void InspectionSnapshot_SerializesJsonAndTextCleanly()
        {
            var snap = new FairyGuiInspectionSnapshot
            {
                Available = true,
                TextInputFocused = true,
                TotalVisited = 2,
                Hovered = new FairyGuiNodeInfo
                {
                    Name = "BtnMark",
                    Path = "BattleMain/BtnMark",
                    TypeName = "GButton",
                    PackageName = "Battle",
                    ItemName = "Btn_Mark",
                    X = 120.5f,
                    Y = 40f,
                    Width = 64f,
                    Height = 64f,
                    Visible = true,
                    Touchable = true,
                    TextPreview = "标点"
                },
                Roots = new List<FairyGuiNodeInfo>
                {
                    new FairyGuiNodeInfo
                    {
                        Name = "BattleMain",
                        Path = "BattleMain",
                        TypeName = "GComponent",
                        Visible = true,
                        ChildCount = 1,
                        Children = new List<FairyGuiNodeInfo>
                        {
                            new FairyGuiNodeInfo
                            {
                                Name = "BtnMark",
                                Path = "BattleMain/BtnMark",
                                TypeName = "GButton",
                                Visible = true,
                                TextPreview = "标点"
                            }
                        }
                    }
                }
            };

            string json = snap.ToJson();
            Assert.Contains("\"available\":true", json);
            Assert.Contains("\"textInputFocused\":true", json);
            Assert.Contains("\"path\":\"BattleMain/BtnMark\"", json);
            Assert.Contains("\"package\":\"Battle\"", json);

            string text = snap.ToText();
            Assert.Contains("BattleMain [GComponent]", text);
            Assert.Contains("BtnMark [GButton]", text);
        }
    }
}
