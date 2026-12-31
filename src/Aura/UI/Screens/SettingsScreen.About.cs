namespace Aura;

/// <summary>What Aura is, its version and how to reach its author.</summary>
internal sealed partial class SettingsScreen
{
    private void DrawAboutSettings()
    {
        _y += Window.Updates.DrawCard(_left, _y, _width) + 4;
        DrawGroup(
            "",
            CreateLinkRow(
                Translate("Source code"),
                Translate("Open source, on GitHub"),
                RepositoryAddress
            ),
            CreateLinkRow(Translate("What's new"), "", RepositoryAddress + "/releases"),
            CreateLinkRow(
                Translate("Do you like Aura?"),
                Translate("Give it a star on GitHub"),
                RepositoryAddress,
                Icons.Star
            )
        );
        DrawGroup(
            "",
            CreateLinkRow(Translate("Terms of use"), "", DocumentsAddress + "TERMS.md"),
            CreateLinkRow(Translate("Privacy policy"), "", DocumentsAddress + "PRIVACY.md"),
            CreateLinkRow(Translate("MIT licence"), "", DocumentsAddress + "LICENSE.md"),
            CreateLinkRow(
                Translate("Third-party software"),
                "",
                DocumentsAddress + "THIRD-PARTY.md"
            )
        );
        _y +=
            8
            + Canvas.DrawParagraph(
                Translate("Aura isn't affiliated with Spotify AB or endorsed by it."),
                _left,
                _y + 4,
                _width,
                13,
                FaintColor
            );
    }

    private void DrawContactSettings()
    {
        (string Name, string Icon, ReportScreen.ReportTopic Topic)[] topics =
        [
            (Translate("Report a problem"), Icons.Warning, ReportScreen.ReportTopic.Problem),
            (Translate("Suggest an idea"), Icons.Star, ReportScreen.ReportTopic.Idea),
            (Translate("Something else"), Icons.Mail, ReportScreen.ReportTopic.Other),
        ];
        DrawCards(
            Translate("Your message"),
            3,
            68,
            [.. topics.Select(topic => topic.Name)],
            -1,
            index => Window.ReportScreen.Open(topics[index].Topic),
            (area, index) =>
                Canvas.DrawIcon(
                    topics[index].Icon,
                    area.X + area.Width / 2,
                    area.Y + area.Height / 2 + 6,
                    28
                )
        );
        DrawGroup(
            "",
            CreateActionRow(Translate("Email"), ProblemReport.Recipient, Translate("Copy"), () =>
            {
                Clipboard.SetText(ProblemReport.Recipient);
                ShowToast(Translate("Address copied."), 3);
            }),
            CreateLinkRow(
                "GitHub",
                Translate("Public: anyone can read it"),
                RepositoryAddress + "/issues"
            )
        );
    }
}
