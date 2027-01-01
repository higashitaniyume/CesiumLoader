using System;

namespace CesiumLoader.SDK.Configuration
{
    /// <summary>配置字段在设置界面中的控件提示。</summary>
    public enum ConfigFieldKindHint
    {
        Auto = 0,
        KeyBinding = 1,
        Choice = 2,
        MultilineText = 3,
        ColorHex = 4
    }

    /// <summary>下拉 / 分段选择的单个候选项。</summary>
    public sealed class ConfigChoice
    {
        public ConfigChoice(string value, ConfigDoc label = null)
        {
            Value = value ?? string.Empty;
            Label = label;
        }

        /// <summary>写入 config.json 的实际值。</summary>
        public string Value { get; }

        /// <summary>可选的多语言显示文案；为 null 时直接显示 <see cref="Value"/>。</summary>
        public ConfigDoc Label { get; }
    }

    /// <summary>
    /// 可选的配置项界面元数据（仅驻留内存，不写入 config.json）。
    /// 用于在游戏内模组设置或外部工具中展示友好的分组、显示名、滑块范围、候选项与重启提示。
    /// </summary>
    public sealed class ConfigFieldMeta
    {
        /// <summary>字段在设置界面中的显示名称（为空时展示原始键名）。</summary>
        public ConfigDoc DisplayName { get; set; }

        /// <summary>所属分组名称（为空时归入“常规”分组）。</summary>
        public ConfigDoc Section { get; set; }

        /// <summary>组内排序权重（越小越靠前，默认 0）。</summary>
        public int Order { get; set; }

        /// <summary>数值下限（与 <see cref="Max"/> 同时设置时渲染滑块）。</summary>
        public double? Min { get; set; }

        /// <summary>数值上限（与 <see cref="Min"/> 同时设置时渲染滑块）。</summary>
        public double? Max { get; set; }

        /// <summary>步进增量（用于 − / + 按钮与滑块吸附）。</summary>
        public double? Step { get; set; }

        /// <summary>候选项列表（字符串或整数枚举的可选集合）。</summary>
        public ConfigChoice[] Choices { get; set; }

        /// <summary>修改后是否需要重启游戏才能完全生效。</summary>
        public bool RequiresRestart { get; set; }

        /// <summary>是否在界面中显示为只读状态。</summary>
        public bool ReadOnly { get; set; }

        /// <summary>是否在界面中隐藏此字段。</summary>
        public bool Hidden { get; set; }

        /// <summary>控件类型提示。</summary>
        public ConfigFieldKindHint KindHint { get; set; }

        /// <summary>创建数值范围元数据。</summary>
        public static ConfigFieldMeta Range(
            double min,
            double max,
            double step,
            ConfigDoc section = null,
            ConfigDoc displayName = null,
            bool requiresRestart = false,
            int order = 0)
        {
            return new ConfigFieldMeta
            {
                Min = min,
                Max = max,
                Step = step,
                Section = section,
                DisplayName = displayName,
                RequiresRestart = requiresRestart,
                Order = order
            };
        }

        /// <summary>创建字符串候选项元数据。</summary>
        public static ConfigFieldMeta Select(
            string[] values,
            ConfigDoc section = null,
            ConfigDoc displayName = null,
            bool requiresRestart = false,
            int order = 0)
        {
            ConfigChoice[] choices = null;
            if (values != null)
            {
                choices = new ConfigChoice[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    choices[i] = new ConfigChoice(values[i]);
                }
            }

            return new ConfigFieldMeta
            {
                Choices = choices,
                KindHint = ConfigFieldKindHint.Choice,
                Section = section,
                DisplayName = displayName,
                RequiresRestart = requiresRestart,
                Order = order
            };
        }

        /// <summary>创建带多语言标签的候选项元数据。</summary>
        public static ConfigFieldMeta Select(
            ConfigChoice[] choices,
            ConfigDoc section = null,
            ConfigDoc displayName = null,
            bool requiresRestart = false,
            int order = 0)
        {
            return new ConfigFieldMeta
            {
                Choices = choices,
                KindHint = ConfigFieldKindHint.Choice,
                Section = section,
                DisplayName = displayName,
                RequiresRestart = requiresRestart,
                Order = order
            };
        }

        /// <summary>创建分组/标记元数据。</summary>
        public static ConfigFieldMeta SectionOf(
            ConfigDoc section,
            bool requiresRestart = false,
            bool readOnly = false,
            ConfigFieldKindHint kindHint = ConfigFieldKindHint.Auto,
            ConfigDoc displayName = null,
            int order = 0)
        {
            return new ConfigFieldMeta
            {
                Section = section,
                DisplayName = displayName,
                RequiresRestart = requiresRestart,
                ReadOnly = readOnly,
                KindHint = kindHint,
                Order = order
            };
        }

        /// <summary>创建需要重启生效的标记元数据。</summary>
        public static ConfigFieldMeta RestartRequired(ConfigDoc section = null, ConfigDoc displayName = null, int order = 0)
        {
            return new ConfigFieldMeta
            {
                Section = section,
                DisplayName = displayName,
                RequiresRestart = true,
                Order = order
            };
        }
    }
}
