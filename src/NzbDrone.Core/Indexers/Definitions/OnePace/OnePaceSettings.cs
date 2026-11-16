using NzbDrone.Core.Annotations;
using NzbDrone.Core.Indexers.Settings;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePaceSettings : NoAuthTorrentBaseSettings
    {
        public OnePaceSettings()
        {
            BaseUrl = "https://onepace.net/en/releases/rss.xml";
            FeedUrl = "https://onepace.net/en/releases/rss.xml";
            CanonicalTableUrl = "https://piracyhub.win/onepace/onepace-arcs.v1.json";
        }

        [FieldDefinition(2, Label = "Feed URL", HelpText = "One Pace RSS feed URL")]
        public string FeedUrl { get; set; }

        [FieldDefinition(3, Label = "Canonical Table URL", HelpText = "Canonical One Pace arc table URL")]
        public string CanonicalTableUrl { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult();
        }
    }
}
