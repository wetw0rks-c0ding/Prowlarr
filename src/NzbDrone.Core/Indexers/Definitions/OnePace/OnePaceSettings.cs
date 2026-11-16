using System;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Indexers.Settings;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Indexers.Definitions.OnePace
{
    public class OnePaceSettingsValidator : AbstractValidator<OnePaceSettings>
    {
        public OnePaceSettingsValidator()
        {
            RuleFor(c => c.BaseSettings).SetValidator(new IndexerCommonSettingsValidator());
            RuleFor(c => c.TorrentBaseSettings).SetValidator(new IndexerTorrentSettingsValidator());

            RuleFor(c => c.BaseUrl)
                .NotEmpty()
                .Must(BeAbsoluteHttpsUrl)
                .WithMessage("Feed URL must be an absolute HTTPS URL.");

            RuleFor(c => c.CanonicalTableUrl)
                .NotEmpty()
                .Must(BeAbsoluteHttpsUrl)
                .WithMessage("Canonical Table URL must be an absolute HTTPS URL (the published canonical table).");
        }

        private static bool BeAbsoluteHttpsUrl(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                   uri.Scheme == Uri.UriSchemeHttps;
        }
    }

    public class OnePaceSettings : NoAuthTorrentBaseSettings
    {
        private static readonly OnePaceSettingsValidator Validator = new();

        public OnePaceSettings()
        {
            BaseUrl = "https://onepace.net/en/releases/rss.xml";
            CanonicalTableUrl = "https://piracyhub.win/onepace/onepace-arcs.v1.json";
        }

        [FieldDefinition(3, Label = "Canonical Table URL", HelpText = "Canonical One Pace arc table URL (must be the published absolute HTTPS URL).")]
        public string CanonicalTableUrl { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
