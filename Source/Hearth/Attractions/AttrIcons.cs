// SPDX-License-Identifier: MIT
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Hearth.Attractions
{
    /// <summary>UI icons of the Attractions page (header, tab, theme). Loaded once on first use and cached; null = missing, callers draw nothing.</summary>
    public static class AttrIcons
    {
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        static Texture2D Get(string id, string path)
        {
            if (cache.TryGetValue(id, out var t)) return t;
            t = ContentFinder<Texture2D>.Get(path, false);
            cache[id] = t;
            return t;
        }

        public static Texture2D Header => Get("header", "UI/HH/Attractions/Page_Header");
        public static Texture2D Tab() => Get("tab", "UI/HH/Attractions/Tab_Attractions");

        public static Texture2D Theme(AttractionTheme th)
        {
            switch (th)
            {
                case AttractionTheme.Shore: return Get("shore", "UI/HH/Attractions/Theme_Shore");
                case AttractionTheme.Snow: return Get("snow", "UI/HH/Attractions/Theme_Snow");
                case AttractionTheme.Heat: return Get("heat", "UI/HH/Attractions/Theme_Heat");
                case AttractionTheme.Wild: return Get("wild", "UI/HH/Attractions/Theme_Wild");
                case AttractionTheme.Underground: return Get("underground", "UI/HH/Attractions/Theme_Underground");
                default: return Get("everywhere", "UI/HH/Attractions/Theme_Everywhere");
            }
        }
    }
}
