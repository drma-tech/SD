using Microsoft.Azure.Cosmos.Linq;
using SD.API.Repository.Core;
using SD.Common.Core.Types;
using SD.Common.Models.Auth;
using SD.Common.Models.List.Tmdb;
using System.Globalization;
using SD.API.Repository;

namespace SD.API.Services
{
    internal class JobService(IHttpClientFactory factory,
        IMainRepository repoMain, IColdRepository repoCold,
        WatchingService watchingService, LoginService loginService, UserService userService, EventService eventService)
    {
        private static async Task RemoveTmdbItem(string? tmdbWriteToken, HttpClient client, ResultCustomList item, MediaType type, DateTime? date, CancellationToken cancellationToken)
        {
            if (date < DateTime.UtcNow.AddDays(-14)) //delete items that are released for more than 2 weeks
            {
                await client.RemoveTmdbListItem((int)EnumLists.ExpectedMovieOfYear, item.id, type, tmdbWriteToken, cancellationToken);
            }
        }

        private static async Task ProcessMovies(HttpClient client, Dictionary<string, string> parameters, WatchingList doc, List<string> newMovies, List<WatchingListItem> moviesToRemove, CancellationToken cancellationToken)
        {
            foreach (var movie in doc.Movies.ToList())
            {
                var uri = TmdbOptions.BaseUri3 + "collection/" + movie.id!.ConfigureParameters(parameters);

                try
                {
                    var collection = await client.GetJsonFromApi<TmdbSeasonFranchise>(uri, cancellationToken);

                    if (collection!.parts.Count > movie.maxItems) //there is new movie in the franchise, update it
                    {
                        movie.maxItems = collection.parts.Count;
                        newMovies.Add(collection.name!);
                    }
                }
                catch (Exception ex)
                {
                    if (ex.Message.Contains("could not be found", StringComparison.OrdinalIgnoreCase))
                    {
                        moviesToRemove.Add(movie);
                        continue;
                    }

                    throw;
                }
            }

            foreach (var movie in moviesToRemove)
            {
                doc.Movies.Remove(movie);
            }
        }

        private static async Task ProcessShows(HttpClient client, Dictionary<string, string> parameters, WatchingList doc, List<string> newSeasons, CancellationToken cancellationToken)
        {
            foreach (var show in doc.Shows)
            {
                var uri = TmdbOptions.BaseUri3 + "tv/" + show.id!.ConfigureParameters(parameters);
                var media = await client.GetJsonFromApi<TVDetail>(uri, cancellationToken);

                if (media!.seasons.Count > show.maxItems) //there is new season in the show, update it
                {
                    show.maxItems = media.seasons.Count;
                    newSeasons.Add(media.name!);
                }
            }
        }

        private async Task ProcessDocs(WatchingList doc, List<string> newMovies, List<string> newSeasons, string? email, string? name, CancellationToken cancellationToken)
        {
            if (doc.Movies.Empty() && doc.Shows.Empty()) //if empty, delete the document
            {
                await repoMain.DeleteItemAsync<WatchingList>(new MainIdentity(MainType.WatchingList, doc.Identity.RawId));
            }
            else
            {
                doc.SyncDate = DateTime.UtcNow;
                await repoMain.UpsertItemAsync(doc);

                if (newMovies.Count != 0 || newSeasons.Count != 0)
                {
                    var userId = doc.Identity.RawId;

                    var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);
                    if (email.NotEmpty())
                    {
                        _ = zepto.SendFollowingTemplate(userId!, email, name, franchises: newMovies.Count != 0 ? string.Join(", ", newMovies) : "No updates", series: newSeasons.Count != 0 ? string.Join(", ", newSeasons) : "No updates", cancellationToken);
                    }
                }
            }
        }

        public async Task ClearExpectedMovies(CancellationToken cancellationToken)
        {
            var cacheKey = $"{TmdbOptions.BaseUri4}list/{(int)EnumLists.ExpectedMovieOfYear}";
            var tmdbWriteToken = ApiStartup.Configurations.TMDB?.WriteToken;
            var client = factory.CreateClient("tmdb");

            var result = await client.GetdTmdbList<CustomList>(cacheKey, tmdbWriteToken, cancellationToken);

            foreach (var item in result?.results ?? [])
            {
                var type = Enum.Parse<MediaType>(item.media_type!);

                if (type == MediaType.movie)
                {
                    var date = item.release_date.NotEmpty() ? DateTime.ParseExact(item.release_date, "yyyy-MM-dd", CultureInfo.CurrentCulture) : (DateTime?)null;

                    await RemoveTmdbItem(tmdbWriteToken, client, item, type, date, cancellationToken);
                }
                else
                {
                    var date = item.first_air_date.NotEmpty() ? DateTime.ParseExact(item.first_air_date, "yyyy-MM-dd", CultureInfo.CurrentCulture) : (DateTime?)null;

                    await RemoveTmdbItem(tmdbWriteToken, client, item, type, date, cancellationToken);
                }
            }
        }

        public async Task ProcessFollowingUpdates(CancellationToken cancellationToken)
        {
            var docs = await watchingService.ListUsers(x => !x.SyncDate.IsDefined() || x.SyncDate == null || x.SyncDate < DateTime.UtcNow.AddDays(-14), cancellationToken);

            var client = factory.CreateClient("tmdb");
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "api_key", TmdbOptions.ApiKey },
                { "language", "en-US" },
                { "append_to_response", "videos" },
            };

            var users = await UserService.ListClerkUsers([.. docs.Select(d => d.Identity.RawId!)]);

            foreach (var doc in docs)
            {
                var newMovies = new List<string>();
                var newSeasons = new List<string>();

                var moviesToRemove = new List<WatchingListItem>();

                var userId = doc.Identity.RawId;
                var user = users.UserListOrCursorPage!.ArrayOfUser!.FirstOrDefault(u => string.Equals(u.Id, userId, StringComparison.OrdinalIgnoreCase)) ?? throw new InvestigationException("Clerk user not found");

                await ProcessMovies(client, parameters, doc, newMovies, moviesToRemove, cancellationToken);
                await ProcessShows(client, parameters, doc, newSeasons, cancellationToken);
                await ProcessDocs(doc, newMovies, newSeasons, user.EmailAddresses[0].EmailAddressValue, user.FirstName, cancellationToken);
            }
        }

        public async Task NotifyInactiveUsers(CancellationToken cancellationToken)
        {
            var predicate = ExpressionExtensions.CreatePredicate<AuthLogin>();
            predicate = predicate.AndAlso(p => (!p.Notified.IsDefined() || !p.Notified) && (!p.Accesses.IsDefined() || !p.Accesses.Any() || p.Accesses.Max(a => a.Date) < DateTimeOffset.UtcNow.AddMonths(-3)));

            var docs = await loginService.ListUsers(predicate, cancellationToken);

            var users = await UserService.ListClerkUsers([.. docs.Select(d => d.Identity.RawId!)]);

            foreach (var doc in docs)
            {
                var userId = doc.Identity.RawId;
                var principal = await repoMain.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("AuthPrincipal null");

                if (principal.GetActiveSubscription() != null) continue; //ignore premium users

                doc.Notified = true;
                await repoCold.UpsertItemAsync(doc);

                var user = users.UserListOrCursorPage!.ArrayOfUser!.FirstOrDefault(u => string.Equals(u.Id, userId, StringComparison.OrdinalIgnoreCase)) ?? throw new InvestigationException("Clerk user not found");

                var zepto = new ZeptoMailClient(factory, ApiStartup.Configurations.ZeptoMail!.ApiKey!);
                if (user.EmailAddresses.NotEmpty())
                {
                    _ = zepto.SendInactiveTemplate(userId!, user.EmailAddresses[0].EmailAddressValue, user.FirstName, cancellationToken);
                }
            }
        }

        public async Task DeleteInactiveUsers(CancellationToken cancellationToken)
        {
            var predicate = ExpressionExtensions.CreatePredicate<AuthLogin>();
            predicate = predicate.AndAlso(p => !p.Accesses.IsDefined() || !p.Accesses.Any() || p.Accesses.Max(a => a.Date) < DateTimeOffset.UtcNow.AddMonths(-6));

            var docs = await loginService.ListUsers(predicate, cancellationToken);

            foreach (var doc in docs)
            {
                var userId = doc.Identity.RawId;
                var principal = await repoMain.ReadItemAsync<AuthPrincipal>(new MainIdentity(MainType.Principal, userId), cancellationToken) ?? throw new InvestigationException("AuthPrincipal null");

                if (principal.GetActiveSubscription() != null) continue; //ignore premium users
                if (!doc.Notified)
                {
                    throw new InvestigationException($"User {userId} has not been notified before deletion.");
                }

                await userService.DeleteUser(userId, deleteClerk: true, cancellationToken);
                await eventService.DeleteEvents(userId);
                await loginService.DeleteLogins(userId);
            }
        }
    }
}