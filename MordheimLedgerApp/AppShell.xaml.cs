using MordheimLedgerApp.Features.Library.MagicSchools;
using MordheimLedgerApp.Features.Warbands;
using MordheimLedgerApp.Features.Warbands.EndOfGame;

namespace MordheimLedgerApp
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();
            Routing.RegisterRoute(nameof(WarbandDetailPage), typeof(WarbandDetailPage));
            Routing.RegisterRoute(nameof(Features.Lobby.OpponentWarbandPage), typeof(Features.Lobby.OpponentWarbandPage));
            Routing.RegisterRoute(nameof(EndOfGamePage), typeof(EndOfGamePage));
            Routing.RegisterRoute(nameof(MagicSchoolListPage), typeof(MagicSchoolListPage));
        }
    }
}
