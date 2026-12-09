using SD.Common.Models.Auth;

namespace SD.WEB.Modules.Auth
{
    public partial class RegisterUserPage
    {
        private bool _terms1 { get; set; }
        private bool _terms2 { get; set; }

        protected override async Task OnInitializedAsync()
        {
            await base.OnInitializedAsync();

            try
            {
                if (AppStateStatic.IsAuthenticated)
                {
                    if (AppStateStatic.Principal == null) //first access
                    {
                        //wait the user answer the terms of use (call CreateAccount)
                    }
                    else //just do login (not a regular flow)
                    {
                        await RegisterLogin(registerLogin: true);
                    }
                }
                else
                {
                    Navigation.NavigateTo($"/{Culture}");
                }
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }

        private async Task CreateAccount()
        {
            try
            {
                if (AppStateStatic.Principal != null) throw new InvalidOperationException("Principal is already set.");
                if (AppStateStatic.User == null) throw new InvalidOperationException("User is null.");

                AppStateStatic.Principal = new AuthPrincipal(AppStateStatic.UserId);

                var platform = await AppStateStatic.GetPlatform(JsRuntime, Cts.Token);
                var country = await AppStateStatic.GetCountry(IpInfoApi, JsRuntime, Cts.Token);

                AppStateStatic.Principal = await PrincipalApi.Add(AppStateStatic.Principal, platform, country, Cts.Token) ?? throw new InvalidOperationException("Failed to create principal.");

                //principal add already register login (so ignore RegisterLogin on MainLayout)
                var now = DateTimeOffset.UtcNow;
                AppStateStatic.LastAccess = now;

                await RegisterLogin(registerLogin: false);
            }
            catch (Exception ex)
            {
                await ProcessException(ex);
            }
        }

        private async Task RegisterLogin(bool registerLogin)
        {
            if (registerLogin)
            {
                var platform = await AppStateStatic.GetPlatform(JsRuntime, Cts.Token);
                var country = await AppStateStatic.GetCountry(IpInfoApi, JsRuntime, Cts.Token);

                await LoginApi.Add(platform, country, Cts.Token);
            }

            Navigation.NavigateTo($"/{Culture}/profile");
        }

        private async Task CancelAndLogout()
        {
            try
            {
                await PrincipalApi.RemoveClerk(Cts.Token);
            }
            finally
            {
                await JsRuntime.Clerk().SignOutAsync(Cts.Token);

                Navigation.NavigateTo($"/{Culture}");

                await JsRuntime.Utils().ClearAllStorage();
            }
        }
    }
}