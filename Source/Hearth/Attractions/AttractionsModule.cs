// SPDX-License-Identifier: MIT
using Verse;

namespace Hearth.Attractions
{
    /// <summary>
    /// Module Attractions (1.4.0, PLAN §1.4): sights that fit the map. Wave 1 only brings the module id, its def folder and the bed hook;
    /// the attractions package fills it (classifier, traits, catalogue, activity, page, settings).
    /// </summary>
    public sealed class AttractionsModule : HearthModuleBase
    {
        public override ModuleId Id => ModuleId.Attractions;

        public override void OnDefsLoaded()
        {
            AttractionBeds.Init();
        }
    }
}
