namespace Aura;

/// <summary>What Aura is, its version and how to reach its author.</summary>
internal sealed partial class SettingsScreen
{
    private void DrawAboutSettings()
    {
        _y += Window.Updates.DrawCard(_left, _y, _width) + 4;
        DrawGroup(
            Translate("An open source project"),
            CreateRow(
                Translate("Made in the open"),
                Translate(
                    "Aura is free, and anyone can read its code, learn from it or help to improve it."
                )
            ),
            CreateLinkRow(Translate("Source code"), "github.com/Shrpp/aura", RepositoryAddress),
            CreateLinkRow(
                Translate("What's new"),
                Translate("The changes of each version"),
                RepositoryAddress + "/releases"
            ),
            CreateLinkRow(
                Translate("Do you like Aura?"),
                Translate("Leave it a star on GitHub. It helps other people find it."),
                RepositoryAddress,
                Icons.Star
            )
        );
        DrawGroup(
            Translate("The small print"),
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
                Translate(
                    "Aura is an independent project. It is not affiliated with Spotify AB or endorsed by it."
                ),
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
            (Translate("Something fails"), Icons.Warning, ReportScreen.ReportTopic.Problem),
            (Translate("I have an idea"), Icons.Star, ReportScreen.ReportTopic.Idea),
            (Translate("Something else"), Icons.Mail, ReportScreen.ReportTopic.Other),
        ];
        DrawCards(
            Translate("What do you want to say?"),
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
            Translate("Other ways"),
            CreateActionRow(Translate("Email"), ProblemReport.Recipient, Translate("Copy"), () =>
            {
                Clipboard.SetText(ProblemReport.Recipient);
                ShowToast(Translate("Address copied."), 3);
            }),
            CreateLinkRow(
                "GitHub",
                Translate("It is public: anyone can read what you write there and answer"),
                RepositoryAddress + "/issues"
            )
        );
    }
}
