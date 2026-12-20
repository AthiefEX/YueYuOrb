using System.Windows;
using System.Windows.Media;
using FloatDesk.Core.Models;
using Microsoft.Win32;
using System.Windows.Media.Imaging;

namespace FloatDesk.App;

public static class ThemeService
{
    public static UiVisualStyle CurrentStyle { get; private set; }

    internal static event Action<AppTheme, bool>? ThemeApplied;

    // Deep-navy / pale-blue palette. Both themes are the same family: the dark set is the light
    // set inverted in value, not a separate look. Accent values are shared so a control never
    // changes identity when the theme flips.
    private static readonly Dictionary<string, (string Light, string Dark)> Palette =
        new Dictionary<string, (string Light, string Dark)>
        {
            ["AccentBrush"] = ("#168FFF", "#3B9EFF"),
            ["AccentDarkBrush"] = ("#0874E8", "#62B6FF"),
            ["AccentSoftBrush"] = ("#E7F1FF", "#16334F"),
            ["AccentPaleBrush"] = ("#F4F9FF", "#102A45"),
            ["AccentOutlineBrush"] = ("#C4DCF7", "#2F5B8A"),
            ["SurfaceBrush"] = ("#F5F9FF", "#07182D"),
            ["SurfaceRaisedBrush"] = ("#FFFFFF", "#102640"),
            ["SurfaceMutedBrush"] = ("#EDF3FD", "#0C2039"),
            ["InkBrush"] = ("#102440", "#F1F7FF"),
            ["MutedInkBrush"] = ("#546D8F", "#AFC5DF"),
            ["SubtleInkBrush"] = ("#7C90AC", "#7C9ABA"),
            ["ControlBorderBrush"] = ("#222B5B8C", "#4A6FA0CC"),
            ["ControlHoverBrush"] = ("#EDF4FF", "#17344F"),
            ["ControlPressedBrush"] = ("#DCEAFF", "#1E4364"),
            ["SettingsCardBrush"] = ("#FFFFFFFF", "#F20D2340"),
            ["SettingsCardSubtleBrush"] = ("#F5FAFFFF", "#F20A1E38"),
            ["SettingsFieldBrush"] = ("#FFFFFFFF", "#F2142D4C"),
            ["SettingsHeaderBrush"] = ("#F2F8FF", "#F00A1F39"),
            ["SettingsInkBrush"] = ("#102440", "#F1F7FF"),
            ["SettingsMutedBrush"] = ("#546D8F", "#AFC5DF"),
            ["SettingsSubtleBrush"] = ("#7C90AC", "#7C9ABA"),
            ["SettingsAccentBrush"] = ("#168FFF", "#3B9EFF"),
            ["SettingsAccentDarkBrush"] = ("#0874E8", "#62B6FF"),
            ["SettingsAccentSoftBrush"] = ("#E7F1FF", "#16334F"),
            ["SettingsAccentPaleBrush"] = ("#F4F9FF", "#102A45"),
            ["SettingsAccentOutlineBrush"] = ("#C4DCF7", "#2F5B8A"),
            ["SettingsLineBrush"] = ("#1F2B5B8C", "#3D5C8FBD"),
            ["SettingsHoverBrush"] = ("#EDF4FF", "#17344F"),
            ["SettingsPressedBrush"] = ("#DCEAFF", "#1E4364"),
            ["SettingsButtonBrush"] = ("#FFFFFFFF", "#F0112642"),
            ["SettingsNavBarBrush"] = ("#D9FBFDFF", "#D90B1F3A"),
            ["SettingsNavBorderBrush"] = ("#8CC9E2FA", "#3D5F8FBF"),
            ["SettingsNavHoverBrush"] = ("#66E4F0FF", "#2E5378A8"),
            ["SettingsSwitchOffBrush"] = ("#24122E52", "#309BC6F5"),
            ["SettingsSwitchKnobBrush"] = ("#FFFFFF", "#EAF2FC"),
            ["SettingsCaptionInkBrush"] = ("#53627A", "#C9DAEC"),
            ["SettingsCaptionHoverBrush"] = ("#1A1C60B4", "#228CC0FA"),
            ["SettingsCaptionPressedBrush"] = ("#2B1C60B4", "#388CC0FA"),
            ["SettingsTonalButtonBrush"] = ("#1116529B", "#1B8CC0FA"),
            ["SettingsTonalButtonHoverBrush"] = ("#1F16529B", "#2B8CC0FA"),
            ["SettingsTonalButtonPressedBrush"] = ("#2B16529B", "#3B8CC0FA"),
            ["SettingsFieldRestBrush"] = ("#0B164A8C", "#1391C3FA"),
            ["SettingsSwitchOnBrush"] = ("#5A98E0", "#4C87CF"),
            ["SettingsSuccessBrush"] = ("#237247", "#8EDAB0"),
            ["SettingsSuccessSoftBrush"] = ("#18238A57", "#292FB879"),
            ["SettingsWarningBrush"] = ("#865608", "#FFD188"),
            ["SettingsWarningSoftBrush"] = ("#1AD49422", "#2ED99B38"),
            ["SettingsDangerBrush"] = ("#B8323D", "#FF9BA0"),
            ["SettingsDangerSoftBrush"] = ("#17E4424A", "#2AF45860"),
            ["SettingsDangerHoverBrush"] = ("#26E4424A", "#42F45860"),
            ["SettingsCloseHoverBrush"] = ("#22E4424A", "#33F45860"),
            ["SettingsCloseHoverInkBrush"] = ("#DC3E46", "#FF7A80"),
            ["SettingsClosePressedBrush"] = ("#D93B43", "#D93B43"),
            ["SettingsClosePressedInkBrush"] = ("#FFFFFF", "#FFFFFF"),
            ["SettingsPopupBrush"] = ("#FFFFFFFF", "#FF0C2240"),
            ["SettingsGridRowBrush"] = ("#F9FFFFFF", "#F20D2340"),
            ["SettingsGridAltRowBrush"] = ("#66F0F7FF", "#66203F60"),
            ["SettingsGridHoverBrush"] = ("#77E8F3FF", "#772A5178"),
            ["SettingsToolbarBrush"] = ("#F2F8FF", "#F00A1E38"),
            ["SettingsScrollTrackBrush"] = ("#0A168FFF", "#0A3B9EFF"),
            ["SettingsScrollThumbBrush"] = ("#8CB7D4F0", "#7E5C82AE"),
            ["SettingsScrollThumbHoverBrush"] = ("#697E99B8", "#A67FA8D2"),
            ["SettingsHeroBrush"] = ("#E9F3FF", "#0A2342"),
            ["SettingsAtmosphereBrush"] = ("#DDEBFA", "#0C2A4A"),
            ["SettingsShellBrush"] = ("#F7FBFF", "#07182D"),
            ["SettingsWindowBackgroundBrush"] = ("#F5F9FF", "#07182D"),
            ["ToolWindowTitleBarBrush"] = ("#EAF2FF", "#0A2342"),
            ["ToolWindowContentBrush"] = ("#F8FBFF", "#0C2340"),
            ["ToolWindowInsetBrush"] = ("#F2F7FF", "#0F2A4C"),
            ["ToolWindowEditorBrush"] = ("#FFFFFF", "#122C4A"),
            ["ToolWindowProxyBrush"] = ("#EAF3FD", "#14304F"),
            ["MenuLabelBrush"] = ("#F5FFFFFF", "#E6E4EFFA"),
            ["MenuStrongBrush"] = ("#102440", "#F4F8FF"),
            ["MenuMutedBrush"] = ("#667B92B7", "#AFC5DF"),
            ["MenuDockGlassBrush"] = ("#E9FFFFFF", "#ED0E2542"),
            ["MenuDockButtonBrush"] = ("#D9FFFFFF", "#E6142C4A"),
            ["MenuDockButtonHoverBrush"] = ("#FFFFFFFF", "#F21E3D5E"),
            // Semi-transparent capsules that sit on top of the glass wheel, so the label keeps
            // reading as a pane of glass rather than a painted pill in both themes.
            ["MenuPillGlassBrush"] = ("#B8FFFFFF", "#B3173357"),
            ["MenuPillBorderBrush"] = ("#8CFFFFFF", "#4D7FB4E0"),
            ["MenuGlassSurfaceBrush"] = ("#F2FFFFFF", "#F2142C4A"),
            // A carved rail needs a mid tone plus a darker edge in light mode, and the inverse in
            // dark mode: the edge always reads as the shadowed inside of the groove.
            ["SettingsSliderGrooveBrush"] = ("#D9E3F0", "#1F3A5A"),
            ["SettingsSliderGrooveEdgeBrush"] = ("#C0CFE3", "#0A1626"),
            ["EndfieldAccentBarBrush"] = ("#168FFF", "#3B9EFF"),
            ["EndfieldProtocolBrush"] = ("#168FFF", "#3B9EFF"),
            ["EndfieldPrimaryButtonBrush"] = ("#2B89F2", "#2B89F2"),
            ["EndfieldPrimaryButtonInkBrush"] = ("#FFFFFF", "#FFFFFF"),
            ["EndfieldPrimaryButtonHoverBrush"] = ("#4BA3FF", "#4BA3FF"),
            ["EndfieldPrimaryButtonHoverInkBrush"] = ("#FFFFFF", "#FFFFFF"),
            ["EndfieldSliderThumbBrush"] = ("#FFFFFF", "#EAF2FC"),
            ["EndfieldRailBgBrush"] = ("#D9E3F0", "#1F3A5A"),
            ["EndfieldRailBorderBrush"] = ("#222B5B8C", "#4A6FA0CC"),
            ["EndfieldTickMinorBrush"] = ("#00000000", "#00000000"),
            ["EndfieldTickMajorBrush"] = ("#00000000", "#00000000"),
            ["EndfieldSliderThumbBorderBrush"] = ("#331A2A3C", "#4A6FA0CC"),
            ["EndfieldSliderThumbLineBrush"] = ("#00000000", "#00000000"),
            ["EndfieldSliderHoverAccentBrush"] = ("#168FFF", "#3B9EFF"),
            ["EndfieldPillBgBrush"] = ("#FFFFFF", "#EAF2FC"),
            ["EndfieldPillInkBrush"] = ("#102440", "#102440"),
            ["EndfieldPillOffBgBrush"] = ("#24122E52", "#309BC6F5"),
            ["EndfieldPillOffInkBrush"] = ("#546D8F", "#AFC5DF"),
            ["EndfieldActiveToolBgBrush"] = ("#1F16529B", "#2B8CC0FA"),
            ["EndfieldSliderFillBrush"] = ("#168FFF", "#3B9EFF"),
            ["EndfieldActiveNavBrush"] = ("#E7F1FF", "#16334F"),
            ["EndfieldActiveNavInkBrush"] = ("#0874E8", "#62B6FF"),
            ["EndfieldArcTrackBrush"] = ("#8CB7D4F0", "#7E5C82AE"),
            ["EndfieldArcThumbBrush"] = ("#168FFF", "#3B9EFF")
        };

    private static readonly Dictionary<string, (string Light, string Dark)> EndfieldPalette = new()
    {
            ["AccentBrush"] = ("#15879C", "#EBD638"),
            ["AccentDarkBrush"] = ("#181A1E", "#F7E318"),
            ["AccentSoftBrush"] = ("#F0F1F3", "#36383B"),
            ["AccentPaleBrush"] = ("#F5F6F8", "#202124"),
            ["AccentOutlineBrush"] = ("#33181A1E", "#2EFFFFFF"),
            ["SurfaceBrush"] = ("#EFF2F5", "#13161B"),
            ["SurfaceRaisedBrush"] = ("#F7F9FB", "#1A1E25"),
            ["SurfaceMutedBrush"] = ("#FFFFFF", "#21262F"),
            ["InkBrush"] = ("#1D2128", "#E8ECF2"),
            ["MutedInkBrush"] = ("#616977", "#8F98A7"),
            ["SubtleInkBrush"] = ("#9099A7", "#5D6675"),
            ["ControlBorderBrush"] = ("#241D2128", "#29E8ECF2"),
            ["ControlHoverBrush"] = ("#F3F6F9", "#2A303A"),
            ["ControlPressedBrush"] = ("#E0E3E7", "#3A3D42"),
            ["SettingsCardBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsCardSubtleBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsFieldBrush"] = ("#E9EDF2", "#16191F"),
            ["SettingsHeaderBrush"] = ("#F7F9FB", "#1A1E25"),
            ["SettingsInkBrush"] = ("#1D2128", "#E8ECF2"),
            ["SettingsMutedBrush"] = ("#616977", "#8F98A7"),
            ["SettingsSubtleBrush"] = ("#9099A7", "#5D6675"),
            ["SettingsAccentBrush"] = ("#15879C", "#EBD638"),
            ["SettingsAccentDarkBrush"] = ("#181A1E", "#F7E318"),
            ["SettingsAccentSoftBrush"] = ("#F0F1F3", "#36383B"),
            ["SettingsAccentPaleBrush"] = ("#F5F6F8", "#202124"),
            ["SettingsAccentOutlineBrush"] = ("#33181A1E", "#2EFFFFFF"),
            ["SettingsLineBrush"] = ("#241D2128", "#29E8ECF2"),
            ["SettingsHoverBrush"] = ("#F3F6F9", "#2A303A"),
            ["SettingsPressedBrush"] = ("#E0E3E7", "#3A3D42"),
            ["SettingsButtonBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsNavBarBrush"] = ("#F7F9FB", "#1A1E25"),
            ["SettingsNavBorderBrush"] = ("#33181A1E", "#2EFFFFFF"),
            ["SettingsNavHoverBrush"] = ("#F3F6F9", "#2A303A"),
            ["SettingsSwitchOffBrush"] = ("#D6DDE6", "#414B59"),
            ["SettingsSwitchKnobBrush"] = ("#A1ABB8", "#AAB5C4"),
            ["SettingsCaptionInkBrush"] = ("#616977", "#8F98A7"),
            ["SettingsCaptionHoverBrush"] = ("#14181A1E", "#24FFFFFF"),
            ["SettingsCaptionPressedBrush"] = ("#E0E3E7", "#3A3D42"),
            ["SettingsTonalButtonBrush"] = ("#15181A1E", "#16FFFFFF"),
            ["SettingsTonalButtonHoverBrush"] = ("#F3F6F9", "#2A303A"),
            ["SettingsTonalButtonPressedBrush"] = ("#E0E3E7", "#3A3D42"),
            ["SettingsFieldRestBrush"] = ("#E9EDF2", "#16191F"),
            ["SettingsSwitchOnBrush"] = ("#FDF7D6", "#33EBD638"),
            ["SettingsSuccessBrush"] = ("#237247", "#8EDAB0"),
            ["SettingsSuccessSoftBrush"] = ("#18238A57", "#292FB879"),
            ["SettingsWarningBrush"] = ("#865608", "#FFD188"),
            ["SettingsWarningSoftBrush"] = ("#1AD49422", "#2ED99B38"),
            ["SettingsDangerBrush"] = ("#B8323D", "#FF9BA0"),
            ["SettingsDangerSoftBrush"] = ("#17E4424A", "#2AF45860"),
            ["SettingsDangerHoverBrush"] = ("#26E4424A", "#42F45860"),
            ["SettingsCloseHoverBrush"] = ("#1FE5535B", "#2EE56B73"),
            ["SettingsCloseHoverInkBrush"] = ("#C93B45", "#FF8088"),
            ["SettingsClosePressedBrush"] = ("#35E5535B", "#47E56B73"),
            ["SettingsClosePressedInkBrush"] = ("#C93B45", "#FF8088"),
            ["SettingsPopupBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsGridRowBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsGridAltRowBrush"] = ("#F3F6F9", "#2A303A"),
            ["SettingsGridHoverBrush"] = ("#F3F6F9", "#2A303A"),
            ["SettingsToolbarBrush"] = ("#F7F9FB", "#1A1E25"),
            ["SettingsScrollTrackBrush"] = ("#12181A1E", "#16FFFFFF"),
            ["SettingsScrollThumbBrush"] = ("#D5D9DF", "#44474C"),
            ["SettingsScrollThumbHoverBrush"] = ("#8F95A0", "#696E77"),
            ["SettingsHeroBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsAtmosphereBrush"] = ("#FFFFFF", "#21262F"),
            ["SettingsShellBrush"] = ("#EFF2F5", "#13161B"),
            ["SettingsWindowBackgroundBrush"] = ("#EFF2F5", "#13161B"),
            ["ToolWindowTitleBarBrush"] = ("#F7F9FB", "#1A1E25"),
            ["ToolWindowContentBrush"] = ("#EFF2F5", "#13161B"),
            ["ToolWindowInsetBrush"] = ("#FFFFFF", "#21262F"),
            ["ToolWindowEditorBrush"] = ("#E9EDF2", "#16191F"),
            ["ToolWindowProxyBrush"] = ("#FFFFFF", "#21262F"),
            ["MenuLabelBrush"] = ("#1D2128", "#E8ECF2"),
            ["MenuStrongBrush"] = ("#1D2128", "#E8ECF2"),
            ["MenuMutedBrush"] = ("#616977", "#8F98A7"),
            ["MenuDockGlassBrush"] = ("#F7F9FB", "#1A1E25"),
            ["MenuDockButtonBrush"] = ("#FDF7D6", "#26EBD638"),
            ["MenuDockButtonHoverBrush"] = ("#E5C624", "#EBD638"),
            ["MenuPillGlassBrush"] = ("#FFFFFF", "#282A2D"),
            ["MenuPillBorderBrush"] = ("#241D2128", "#29E8ECF2"),
            ["MenuGlassSurfaceBrush"] = ("#FFFFFF", "#282A2D"),
            ["SettingsSliderGrooveBrush"] = ("#D6DDE6", "#414B59"),
            ["SettingsSliderGrooveEdgeBrush"] = ("#D6DDE6", "#414B59"),
            ["EndfieldAccentBarBrush"] = ("#E5C624", "#EBD638"),
            ["EndfieldProtocolBrush"] = ("#15879C", "#48C6DA"),
            ["EndfieldPrimaryButtonBrush"] = ("#FDF7D6", "#26EBD638"),
            ["EndfieldPrimaryButtonInkBrush"] = ("#1D2128", "#E8ECF2"),
            ["EndfieldPrimaryButtonHoverBrush"] = ("#E5C624", "#EBD638"),
            ["EndfieldPrimaryButtonHoverInkBrush"] = ("#16181C", "#16181C"),
            ["EndfieldSliderThumbBrush"] = ("#FFFFFF", "#F4F6F8"),
            ["EndfieldRailBgBrush"] = ("#E2E7EE", "#15181D"),
            ["EndfieldRailBorderBrush"] = ("#2E181C22", "#29FFFFFF"),
            ["EndfieldTickMinorBrush"] = ("#38181C22", "#38FFFFFF"),
            ["EndfieldTickMajorBrush"] = ("#73181C22", "#73FFFFFF"),
            ["EndfieldSliderThumbBorderBrush"] = ("#2B323C", "#7314161A"),
            ["EndfieldSliderThumbLineBrush"] = ("#C72B323C", "#C72B323C"),
            ["EndfieldSliderHoverAccentBrush"] = ("#C9A800", "#F2E022"),
            ["EndfieldPillBgBrush"] = ("#1C2026", "#F4F6F8"),
            ["EndfieldPillInkBrush"] = ("#F5F7FA", "#14161A"),
            ["EndfieldPillOffBgBrush"] = ("#DDE3EA", "#3B4048"),
            ["EndfieldPillOffInkBrush"] = ("#5D6673", "#A2AAB7"),
            ["EndfieldActiveToolBgBrush"] = ("#1FE0C10E", "#1FF2E022"),
            ["EndfieldSliderFillBrush"] = ("#E5C624", "#EBD638"),
            ["EndfieldActiveNavBrush"] = ("#FFFFFF", "#21262F"),
            ["EndfieldActiveNavInkBrush"] = ("#1D2128", "#E8ECF2"),
            ["EndfieldArcTrackBrush"] = ("#2E181A1E", "#38E8EBF0"),
            ["EndfieldArcThumbBrush"] = ("#E5C624", "#EBD638")
    };

    public static void ApplyToResources(
        ResourceDictionary resources,
        AppTheme requested,
        bool highContrast,
        bool systemUsesDarkTheme) =>
        ApplyToResources(resources, requested, highContrast, systemUsesDarkTheme, UiVisualStyle.CloudMoonGlass);

    public static void ApplyToResources(
        ResourceDictionary resources,
        AppTheme requested,
        bool highContrast,
        bool systemUsesDarkTheme,
        UiVisualStyle style)
    {
        resources["SettingsHighContrast"] = highContrast;
        var endfield = !highContrast && style == UiVisualStyle.Endfield;
        resources["IsEndfieldStyle"] = endfield;
        resources["ToolWindowChromeCornerRadius"] = new CornerRadius(endfield ? 6 : 16);
        resources["UiVisualStyle"] = style;
        var dark = IsDarkActive(requested, systemUsesDarkTheme);
        ApplyEndfieldTextures(resources, endfield, dark);
        if (highContrast)
        {
            foreach (var key in Palette.Keys)
            {
                resources[key] = key switch
                {
                    "EndfieldPrimaryButtonBrush" or "EndfieldPrimaryButtonHoverBrush" => SystemColors.HighlightBrush,
                    "EndfieldPrimaryButtonInkBrush" or "EndfieldPrimaryButtonHoverInkBrush" => SystemColors.HighlightTextBrush,
                    "EndfieldRailBgBrush" or "EndfieldPillOffBgBrush" or "EndfieldActiveToolBgBrush" => SystemColors.ControlBrush,
                    "EndfieldRailBorderBrush" or "EndfieldTickMinorBrush" or "EndfieldTickMajorBrush"
                        or "EndfieldSliderThumbBorderBrush" or "EndfieldSliderThumbLineBrush"
                        or "EndfieldPillOffInkBrush" => SystemColors.ControlTextBrush,
                    "EndfieldSliderHoverAccentBrush" or "EndfieldPillBgBrush" => SystemColors.HighlightBrush,
                    "EndfieldPillInkBrush" => SystemColors.HighlightTextBrush,
                    "SettingsSwitchOffBrush" => SystemColors.GrayTextBrush,
                    "SettingsCloseHoverInkBrush" or "SettingsClosePressedInkBrush" => SystemColors.HighlightTextBrush,
                    "SettingsSwitchOnBrush" or "SettingsCloseHoverBrush" or "SettingsClosePressedBrush" => SystemColors.HighlightBrush,
                    "SettingsTonalButtonBrush" or "SettingsTonalButtonHoverBrush" or "SettingsTonalButtonPressedBrush"
                        or "SettingsCaptionHoverBrush" or "SettingsCaptionPressedBrush"
                        or "SettingsDangerHoverBrush" => SystemColors.ControlBrush,
                    _ when key.EndsWith("SoftBrush", StringComparison.Ordinal) => SystemColors.ControlBrush,
                    _ when key.Contains("Ink", StringComparison.Ordinal) || key.Contains("Label", StringComparison.Ordinal)
                        || key.Contains("Muted", StringComparison.Ordinal) || key.Contains("Success", StringComparison.Ordinal)
                        || key.Contains("Warning", StringComparison.Ordinal) || key == "SettingsDangerBrush"
                        || key == "SettingsAccentDarkBrush" => SystemColors.WindowTextBrush,
                    _ when key.Contains("Line", StringComparison.Ordinal) || key.Contains("Border", StringComparison.Ordinal)
                        || key.Contains("Accent", StringComparison.Ordinal) || key.Contains("Thumb", StringComparison.Ordinal) => SystemColors.HighlightBrush,
                    _ => SystemColors.WindowBrush
                };
            }
            SetWindowBackgrounds(resources, SystemColors.WindowBrush);
            return;
        }
        foreach (var (key, colors) in GetPalette(style))
            SetBrush(resources, key, dark ? colors.Dark : colors.Light);
        SetWindowBackgrounds(resources, (Brush)resources[endfield ? "EndfieldToolContentTopoBrush" : "ToolWindowContentBrush"]);
    }

    private static readonly Geometry EndfieldContours = FrozenGeometry(
        "M44,118 C41,75 92,38 161,32 C228,25 268,68 310,64 C355,60 393,24 460,34 C528,44 604,78 605,134 C606,176 558,217 496,224 C435,231 389,204 345,216 C286,231 245,254 173,246 C98,238 49,189 44,118 Z " +
        "M66,119 C61,88 106,54 163,50 C222,44 265,88 312,83 C364,77 398,44 459,52 C520,61 586,91 585,134 C584,171 548,201 493,207 C430,214 388,185 340,198 C281,213 236,236 175,228 C111,220 73,180 66,119 Z " +
        "M91,121 C83,98 121,72 169,70 C214,67 263,107 315,102 C368,97 404,63 457,71 C508,78 566,103 564,135 C560,168 533,185 491,190 C430,199 387,168 335,179 C273,194 238,221 178,209 C122,200 100,166 91,121 Z " +
        "M116,123 C116,98 151,84 179,90 C214,97 234,125 234,145 C234,173 210,193 178,190 C145,187 119,161 116,123 Z " +
        "M139,128 C137,111 162,102 181,109 C201,116 216,131 215,148 C215,163 200,176 180,172 C158,168 141,151 139,128 Z " +
        "M381,138 C384,109 425,87 460,90 C498,93 546,113 543,137 C540,160 517,172 490,173 C444,176 378,169 381,138 Z " +
        "M408,136 C414,118 439,106 463,109 C488,112 522,122 520,137 C517,152 496,156 475,155 C442,154 402,151 408,136 Z " +
        "M173,137 H185 M179,131 V143 M461,132 H473 M467,126 V138 M322,159 H332 M327,154 V164 M607,235 H615 M611,231 V239");
    private static readonly Geometry EndfieldHatch = FrozenGeometry("M-1,1 L1,-1 M-1,8 L8,-1 M6,8 L8,6");
    private static readonly Rect ContourTile = new(0, 0, 640, 280);
    private static readonly Rect HatchTile = new(0, 0, 7, 7);

    private static void ApplyEndfieldTextures(ResourceDictionary resources, bool enabled, bool dark)
    {
        const string transparent = "#00000000";
        var topoInk = EndfieldTopoInk(dark);
        var hatchInk = dark ? "#08E8ECF2" : "#061D2128";

        Brush Texture(Rect tile, Geometry geometry, string ink, string ground = transparent) =>
            enabled ? EndfieldTexture(tile, geometry, ink, ground) : Brushes.Transparent;

        string ThemeColor(string key)
        {
            var colors = EndfieldPalette[key];
            return dark ? colors.Dark : colors.Light;
        }

        var ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ThemeColor("SettingsInkBrush")));
        var accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ThemeColor("EndfieldAccentBarBrush")));
        var logoDrawing = new DrawingGroup();
        logoDrawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 64, 64))));
        logoDrawing.Children.Add(new GeometryDrawing(null, new Pen(ink, 2.5),
            Geometry.Parse("M13,4 H51 L60,13 V51 L51,60 H13 L4,51 V13 Z")));
        logoDrawing.Children.Add(new GeometryDrawing(ink, null,
            Geometry.Parse("M33,15 C23,16 17,24 17,33 C17,43 25,49 34,48 C39,48 43,45 46,41 C36,44 26,37 26,27 C26,22 29,18 33,15 Z")));
        logoDrawing.Children.Add(new GeometryDrawing(accent, null,
            Geometry.Parse("M45,15 L51,21 45,27 39,21 Z M11,50 H23 V53 H11 Z")));
        var logo = new DrawingImage(logoDrawing);
        logo.Freeze();
        resources["EndfieldBrandLogoDrawingImage"] = logo;

        var sectionMarker = new DrawingBrush(new GeometryDrawing(accent, null, new RectangleGeometry(new Rect(0, 0, 3, 15))))
        {
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Center
        };
        sectionMarker.Freeze();
        resources["EndfieldSectionMarker"] = sectionMarker;

        resources["EndfieldTopoBrush"] = Texture(ContourTile, EndfieldContours, topoInk);
        resources["EndfieldDiagHatchBrush"] = Texture(HatchTile, EndfieldHatch, hatchInk);
        resources["EndfieldCardTopoBrush"] = Texture(ContourTile, EndfieldContours, EndfieldCardTopoInk(dark), ThemeColor("SettingsCardBrush"));
        resources["EndfieldHoverTopoBrush"] = Texture(ContourTile, EndfieldContours, EndfieldCardTopoInk(dark), ThemeColor("SettingsHoverBrush"));
        resources["EndfieldToolContentTopoBrush"] = Texture(ContourTile, EndfieldContours, topoInk, ThemeColor("ToolWindowContentBrush"));
        resources["EndfieldTitleHatchBrush"] = Texture(HatchTile, EndfieldHatch, hatchInk, ThemeColor("ToolWindowTitleBarBrush"));
        resources["EndfieldDockBrush"] = Texture(HatchTile, EndfieldHatch, hatchInk, dark ? "#E021262F" : "#EBF7F9FB");
        SetBrush(resources, "EndfieldDockBorderBrush", dark ? "#29FFFFFF" : "#2416181C");
        SetBrush(resources, "EndfieldOrbMenuBrush", dark ? "#EB1E1F22" : "#F0FFFFFF");
        SetBrush(resources, "EndfieldOrbMenuBorderBrush", dark ? "#24FFFFFF" : "#2416181C");
        SetBrush(resources, "EndfieldTranslationResultBrush", dark ? "#26EBD638" : "#FDF7D6");
    }

    private static string EndfieldTopoInk(bool dark) => dark ? "#16E8ECF2" : "#141D2128";

    private static string EndfieldCardTopoInk(bool dark) => dark ? "#0FE8ECF2" : "#0D1D2128";

    private static Geometry FrozenGeometry(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private static DrawingBrush EndfieldTexture(Rect tile, Geometry path, string ink, string ground)
    {
        var background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ground));
        var pen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(ink)), 1);
        var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(tile) };
        drawing.Children.Add(new GeometryDrawing(background, null, new RectangleGeometry(tile)));
        // The tile brushes are frozen and can be used by independent WPF dispatchers.
        drawing.Children.Add(new GeometryDrawing(null, pen, path));
        var brush = new DrawingBrush(drawing)
        {
            Viewbox = tile,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = tile,
            ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile,
            Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Whether the app currently renders its dark palette. Surfaces that carry their own colours
    /// (the wheel name capsules) need the same answer the resource swap used, including the
    /// "follow the system" case.
    /// </summary>
    public static bool IsDarkActive(AppTheme requested) =>
        IsDarkActive(requested, SystemUsesDarkTheme());

    public static bool IsDarkActive(AppTheme requested, bool systemUsesDarkTheme) =>
        requested == AppTheme.Dark ||
        (requested == AppTheme.System && systemUsesDarkTheme);

    public static void Apply(AppTheme requested) => Apply(requested, UiVisualStyle.CloudMoonGlass);

    public static void Apply(AppTheme requested, UiVisualStyle style)
    {
        CurrentStyle = style;
        var systemUsesDarkTheme = SystemUsesDarkTheme();
        ApplyToResources(
            System.Windows.Application.Current.Resources,
            requested,
            SystemParameters.HighContrast,
            systemUsesDarkTheme,
            style);
        ThemeApplied?.Invoke(requested, IsDarkActive(requested, systemUsesDarkTheme));
    }

    public static void ApplyCustomBackground(AppSettings settings, string assetsDirectory)
    {
        if (Application.Current is not { } app) return;
        var resources = app.Resources;
        var dark = IsDarkActive(settings.General.Theme);
        var palette = GetPalette(settings.General.UiStyle);
        var highContrast = SystemParameters.HighContrast;
        foreach (var key in new[] { "SettingsWindowBackgroundBrush", "SettingsShellBrush", "ToolWindowContentBrush", "SettingsCardBrush" })
        {
            if (highContrast) resources[key] = SystemColors.WindowBrush;
            else { var colors = palette[key]; SetBrush(resources, key, dark ? colors.Dark : colors.Light); }
        }
        if (highContrast)
        {
            SetWindowBackgrounds(resources, SystemColors.WindowBrush);
            return;
        }

        var endfield = settings.General.UiStyle == UiVisualStyle.Endfield;
        var contours = endfield ? (Brush)resources["EndfieldTopoBrush"] : null;
        var custom = settings.CustomBackground;
        Color Ground(string key)
        {
            var colors = palette[key];
            return (Color)ColorConverter.ConvertFromString(dark ? colors.Dark : colors.Light);
        }

        if (endfield)
        {
            foreach (var (resource, ground) in new[]
            {
                ("EndfieldCardTopoBrush", "SettingsCardBrush"),
                ("EndfieldToolContentTopoBrush", "ToolWindowContentBrush")
            })
            {
                resources[resource] = EndfieldTexture(ContourTile, EndfieldContours,
                    resource == "EndfieldCardTopoBrush" ? EndfieldCardTopoInk(dark) : EndfieldTopoInk(dark),
                    Ground(ground).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        var toolGround = Ground("ToolWindowContentBrush");
        if (custom.Enabled && LoadBackground(Path.Combine(assetsDirectory, "background.png")) is { } global)
        {
            var opacity = ContrastAdjustedOpacity(custom.Opacity, global.Luminance, dark);
            foreach (var key in new[] { "SettingsWindowBackgroundBrush", "SettingsShellBrush", "ToolWindowContentBrush" })
                resources[key] = CreateBackgroundBrush(global.Frame, Ground(key), opacity);
            if (contours is not null)
                resources["EndfieldToolContentTopoBrush"] = CreateBackgroundBrush(global.Frame, toolGround, opacity, contours);

            var risk = dark ? global.Luminance : 1 - global.Luminance;
            var cardColor = Ground("SettingsCardBrush");
            cardColor.A = (byte)Math.Clamp(190 + (int)Math.Round(risk * 42), 150, 238);
            var cardBrush = new SolidColorBrush(cardColor);
            cardBrush.Freeze();
            resources["SettingsCardBrush"] = cardBrush;
            if (endfield)
                resources["EndfieldCardTopoBrush"] = EndfieldTexture(
                    ContourTile, EndfieldContours, EndfieldCardTopoInk(dark),
                    cardColor.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var fallback = (Brush)resources[endfield ? "EndfieldToolContentTopoBrush" : "ToolWindowContentBrush"];
        resources["AssistantWindowBackgroundBrush"] = WindowBackground("assistant", custom.Assistant);
        resources["NotesWindowBackgroundBrush"] = WindowBackground("notes", custom.Notes);
        resources["BrowserWindowBackgroundBrush"] = WindowBackground("browser", custom.Browser);

        Brush WindowBackground(string target, WindowCustomBackgroundSettings? window)
        {
            if (window is not { Enabled: true }) return fallback;
            var path = WindowBackgroundPath(assetsDirectory, target);
            return LoadBackground(path) is { } image
                ? CreateBackgroundBrush(image.Frame, toolGround, ContrastAdjustedOpacity(window.Opacity, image.Luminance, dark), contours)
                : fallback;
        }
    }

    private static void SetWindowBackgrounds(ResourceDictionary resources, Brush brush)
    {
        resources["AssistantWindowBackgroundBrush"] = brush;
        resources["NotesWindowBackgroundBrush"] = brush;
        resources["BrowserWindowBackgroundBrush"] = brush;
    }

    internal static string WindowBackgroundPath(string assetsDirectory, string target) =>
        Path.Combine(assetsDirectory, $"background-{target}.png");

    internal static bool HasActiveWindowBackground(Brush? brush) =>
        brush is DrawingBrush { Drawing: DrawingGroup drawing } &&
        drawing.Children.OfType<DrawingGroup>().Any(layer => layer.Children.OfType<ImageDrawing>().Any());

    internal static Color WindowBackgroundBaseColor(Brush? brush, Color fallback) =>
        brush switch
        {
            SolidColorBrush solid => solid.Color,
            DrawingBrush { Drawing: DrawingGroup { Children.Count: > 0 } drawing }
                when drawing.Children[0] is GeometryDrawing { Brush: SolidColorBrush ground } => ground.Color,
            _ => fallback
        };

    private static (BitmapImage Frame, double Luminance)? LoadBackground(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var frame = new BitmapImage();
            frame.BeginInit();
            frame.CacheOption = BitmapCacheOption.OnLoad;
            frame.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            frame.UriSource = new Uri(path);
            frame.DecodePixelWidth = 2048;
            frame.EndInit();
            frame.Freeze();
            return (frame, AverageLuminance(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
            or InvalidOperationException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    private static double ContrastAdjustedOpacity(double requested, double luminance, bool dark)
    {
        // Bright photos under light text and dark photos under dark text need a stronger palette wash.
        var ceiling = dark ? 0.92 - 0.57 * luminance : 0.35 + 0.57 * luminance;
        return Math.Min(Math.Clamp(requested, 0, 1), ceiling);
    }

    private static DrawingBrush CreateBackgroundBrush(BitmapSource frame, Color ground, double opacity, Brush? contours = null)
    {
        var bounds = new Rect(0, 0, frame.PixelWidth, frame.PixelHeight);
        var geometry = new RectangleGeometry(bounds);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(ground), null, geometry));
        var image = new DrawingGroup { Opacity = opacity };
        image.Children.Add(new ImageDrawing(frame, bounds));
        drawing.Children.Add(image);
        if (contours is not null)
            drawing.Children.Add(new GeometryDrawing(contours, null, geometry));
        var brush = new DrawingBrush(drawing) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Perceived brightness (0 = black, 1 = white) of the chosen wallpaper, measured on a 48px
    /// thumbnail. Used only to pick a scrim strength; it never changes the text colour, so the
    /// palette stays the single source of truth for contrast.
    /// </summary>
    private static double AverageLuminance(string path)
    {
        var thumb = new BitmapImage();
        thumb.BeginInit();
        thumb.CacheOption = BitmapCacheOption.OnLoad;
        thumb.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        thumb.UriSource = new Uri(path);
        thumb.DecodePixelWidth = 48;
        thumb.EndInit();
        thumb.Freeze();

        var converted = new FormatConvertedBitmap(thumb, PixelFormats.Bgra32, null, 0);
        var width = converted.PixelWidth; var height = converted.PixelHeight;
        if (width <= 0 || height <= 0) return 0.5;
        var pixels = new byte[width * height * 4];
        converted.CopyPixels(pixels, width * 4, 0);

        var total = 0d;
        for (var index = 0; index < pixels.Length; index += 4)
            total += (0.0722 * pixels[index] + 0.7152 * pixels[index + 1] + 0.2126 * pixels[index + 2]) / 255d;
        return Math.Clamp(total / (width * height), 0, 1);
    }

    public static bool SystemUsesDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return Convert.ToInt32(
                key?.GetValue("AppsUseLightTheme", 1),
                System.Globalization.CultureInfo.InvariantCulture) == 0;
        }
        catch
        {
            return false;
        }
    }

    private static Dictionary<string, (string Light, string Dark)> GetPalette(UiVisualStyle style) =>
        style == UiVisualStyle.Endfield ? EndfieldPalette : Palette;

    private static void SetBrush(
        ResourceDictionary resources,
        string key,
        string color)
    {
        var replacement = new SolidColorBrush(
            (Color)ColorConverter.ConvertFromString(color));
        replacement.Freeze();
        resources[key] = replacement;
    }
}
