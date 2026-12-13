/*
ExifGlass - AI & EXIF metadata viewer
Copyright (C) 2023 - 2027 DUONG DIEU PHAP
Project homepage: https://github.com/d2phap/ExifGlass

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SusanooUI;

namespace ExifGlass.Gallery;

/// <summary>
/// What the template audit found under a visual: controls drawn by a theme that isn't the app's own.
/// </summary>
public sealed record TemplateAuditResult(IReadOnlyList<string> Failures, int Checked)
{
    #region Properties

    /// <summary>
    /// Gets whether no control failed.
    /// </summary>
    public bool Passed => Failures.Count == 0;

    #endregion // Properties
}


/// <summary>
/// Finds controls still on a SimpleTheme template: every templated control under a visual must take a ControlTheme of the design system or the app.
/// </summary>
public static class TemplateAudit
{
    #region Fields and constants

    /// <summary>
    /// The resource key that marks a style file as the app's own: the design system's theme, or a style file built on it.
    /// </summary>
    public const string OWN_STYLES = SusanooTheme.MARKER_KEY;

    #endregion // Fields and constants


    #region Public methods

    /// <summary>
    /// Checks each templated control under a visual, the visual included; one with no theme, or a theme from a style file not marked <see cref="OWN_STYLES"/>, fails.
    /// </summary>
    public static TemplateAuditResult Run(Visual root)
    {
        var ours = OurThemes();
        foreach (var element in root.GetSelfAndVisualDescendants().OfType<StyledElement>())
        {
            // HasResources first: reading Resources creates a dictionary on every element
            if (((IResourceNode)element).HasResources) Collect(element.Resources, ours);
        }
        var failures = new SortedSet<string>(StringComparer.Ordinal);
        var checkedCount = 0;

        foreach (var visual in root.GetSelfAndVisualDescendants())
        {
            if (visual is not TemplatedControl control) continue;

            checkedCount++;
            var key = control.StyleKey;
            var theme = control.Theme ?? Implicit(control, key);
            if (theme is not null && ours.Contains(theme)) continue;

            var name = key.Name;
            failures.Add((theme is null ? $"{name} (no theme)" : name) + (control.TemplatedParent is { } parent ? $" in {parent.GetType().Name}" : string.Empty));
        }

        return new TemplateAuditResult([.. failures], checkedCount);
    }

    #endregion // Public methods


    #region Private methods

    // as Avalonia finds it: the style key's theme, else its base type's, so an app's UserControl takes UserControl's
    private static ControlTheme? Implicit(TemplatedControl control, Type key)
    {
        for (Type? type = key; type is not null; type = type.BaseType)
        {
            if (control.TryFindResource(type, control.ActualThemeVariant, out var found) && found is ControlTheme theme) return theme;
        }

        return null;
    }


    // every ControlTheme in the app's resources and in our own style files (the theme's, and the table's on Simple.v2); SimpleTheme keeps its own inside the theme
    private static HashSet<ControlTheme> OurThemes()
    {
        var set = new HashSet<ControlTheme>(ReferenceEqualityComparer.Instance);
        if (Application.Current is not { } app) return set;

        Collect(app.Resources, set);
        // a compiled StyleInclude is a plain Styles at run time, so our style files carry a marker resource
        foreach (var style in app.Styles)
        {
            if (style is Styles { Resources: { } resources } && resources.ContainsKey(OWN_STYLES)) Collect(resources, set);
        }

        return set;
    }


    private static void Collect(IResourceDictionary dictionary, HashSet<ControlTheme> set)
    {
        // a compiled theme stays a deferred factory until first looked up, so look each key up rather than read Values
        foreach (var key in dictionary.Keys.ToList())
        {
            if (dictionary.TryGetResource(key, null, out var value) && value is ControlTheme theme) set.Add(theme);
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            if (merged is ResourceInclude { Loaded: { } loaded }) Collect(loaded, set);
            else if (merged is IResourceDictionary inner) Collect(inner, set);
        }
    }

    #endregion // Private methods
}
