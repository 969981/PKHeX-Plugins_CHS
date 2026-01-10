using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;

namespace AutoModPlugins.GUI;

/// <summary>
/// Settings editing form for Auto Legality Mod.
/// 自动合法性模组的设置编辑窗体。
/// </summary>
public partial class ALMSettings : Form
{
    private readonly PluginSettings pluginSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="ALMSettings"/> class.
    /// 初始化 <see cref="ALMSettings"/> 类的新实例。
    /// </summary>
    /// <param name="obj">The plugin settings object</param>
    public ALMSettings(PluginSettings obj)
    {
        pluginSettings = obj;
        InitializeComponent();
        EditSettingsProperties(obj);
        PG_Settings.SelectedObject = obj;
        this.TranslateInterface(WinFormsTranslator.CurrentLanguage);
        var parent = FindForm();
        if (parent != null)
            this.CenterToForm(parent);
    }

    private void SettingsEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.W && ModifierKeys == Keys.Control)
            Close();
    }

    private void ALMSettings_FormClosing(object sender, FormClosingEventArgs e)
    {
        // ALM Settings
        ShowdownSetLoader.SetAPILegalitySettings(pluginSettings);
        pluginSettings.Save();
    }

    /// <summary>
    /// Edits the settings properties to include localized descriptions.
    /// 编辑设置属性以包含本地化描述。
    /// </summary>
    private static void EditSettingsProperties(object settings)
    {
        var lang = WinFormsTranslator.CurrentLanguage;
        var translation = WinFormsTranslator.GetContext(lang);
        var type_descriptor = TypeDescriptor.GetProvider(settings).GetTypeDescriptor(settings);
        if (type_descriptor == null)
            return;
        var ctd = new PropertyOverridingTypeDescriptor(type_descriptor);
        foreach (var pd in TypeDescriptor.GetProperties(settings).OfType<PropertyDescriptor>())
        {
            var desc = "Property Description needs to be defined. Please raise this issue on GitHub or at the discord: https://discord.gg/tDMvSRv";
            if (pd.Description.Length != 0)
                desc = translation.GetTranslatedText($"{pd.Name}_description", pd.Description);

            var category = "Uncategorized Settings";
            if (pd.Category != "Misc")
                category = translation.GetTranslatedText($"{pd.Name}_category", pd.Category);

            if (desc == null || category == null)
                throw new Exception("Category / Description translations are null");

            PropertyDescriptor pd2 = TypeDescriptor.CreateProperty(settings.GetType(), pd, new DescriptionAttribute(desc), new CategoryAttribute(category));
            ctd.OverrideProperty(pd2);
        }
        TypeDescriptor.AddProvider(new TypeDescriptorOverridingProvider(ctd), settings);
    }
}

/// <summary>
/// Custom type descriptor to override property attributes (like Description) at runtime.
/// 自定义类型描述符，用于在运行时重写属性特性（如描述）。
/// </summary>
public class PropertyOverridingTypeDescriptor(ICustomTypeDescriptor parent) : CustomTypeDescriptor(parent)
{
    private readonly Dictionary<string, PropertyDescriptor> overridePds = [];

    public void OverrideProperty(PropertyDescriptor pd)
    {
        overridePds[pd.Name] = pd;
    }

    public override object GetPropertyOwner(PropertyDescriptor? pd)
    {
        var o = base.GetPropertyOwner(pd);
        return o ?? this;
    }

    public PropertyDescriptorCollection GetPropertiesImpl(PropertyDescriptorCollection pdc)
    {
        var pdl = new List<PropertyDescriptor>(pdc.Count + 1);

        foreach (PropertyDescriptor pd in pdc)
            pdl.Add(overridePds.GetValueOrDefault(pd.Name, pd));

        return new PropertyDescriptorCollection([.. pdl]);
    }

    public override PropertyDescriptorCollection GetProperties()
    {
        return GetPropertiesImpl(base.GetProperties());
    }

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes)
    {
        return GetPropertiesImpl(base.GetProperties(attributes));
    }
}

/// <summary>
/// Type description provider that returns the custom type descriptor.
/// 返回自定义类型描述符的类型描述提供程序。
/// </summary>
public class TypeDescriptorOverridingProvider(ICustomTypeDescriptor ctd) : TypeDescriptionProvider
{
    public override ICustomTypeDescriptor GetTypeDescriptor(Type? objectType, object? instance) => ctd;
}