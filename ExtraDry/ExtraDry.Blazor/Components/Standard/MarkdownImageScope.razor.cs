using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;

namespace ExtraDry.Blazor.Components.Standard;

public partial class MarkdownImageScope : ComponentBase
{

    /// <summary>
    /// The entity that defines this image scope, e.g. a website, a form template or a form
    /// field. Scopes can be nested. Images pasted into a Markdown editor are stored against the
    /// nearest scope, while the image gallery shows the images of all enclosing scopes.
    /// </summary>
    [Parameter, EditorRequired]
    public IUniqueIdentifier Scope { get; set; } = null!;

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public bool CacheBusting { get; set; } = true;

    [CascadingParameter]
    private MarkdownImageScope? Parent { get; set; }

    /// <summary>
    /// This scope and all enclosing scopes, nearest first.
    /// </summary>
    public IReadOnlyList<IUniqueIdentifier> Chain => [Scope, .. Parent?.Chain ?? []];

    public string CacheBustImages(string html)
    {
        if(!CacheBusting) {
            return html;
        }

        // Group 0 => everything.
        // Group 1 => the guid.
        // Group 2 => maybe the intermediate slash.
        html = Regex.Replace(html, @"/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})(/)*[0-9a-z_-]+\.[a-z]+",
            match => $"{match.Value}{GuidToCacheBuster(match.Groups[1].Value)}");

        return html;

        static string GuidToCacheBuster(string guid)
        {
            if(Guid.TryParse(guid, out var parsedGuid)) {
                var lastVersioned = DateTime.UtcNow;
                if(cacheBusters.TryGetValue(parsedGuid, out var value1)) {
                    lastVersioned = value1;
                }
                else {
                    cacheBusters.Add(parsedGuid, lastVersioned);
                }
                return "?v=" + lastVersioned.ToString("o");
            }
            else {
                return "";
            }
        }
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Should only be called if user has access to instance.")]
    public void InvalidateImage(Guid uuid)
    {
        if(cacheBusters.ContainsKey(uuid)) {
            cacheBusters[uuid] = DateTime.UtcNow;
        }
        else {
            cacheBusters.Add(uuid, DateTime.UtcNow);
        }
    }

    private static readonly Dictionary<Guid, DateTime> cacheBusters = new();

}
