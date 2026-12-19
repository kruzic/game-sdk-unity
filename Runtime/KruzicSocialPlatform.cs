// Unity marks the Social API obsolete (CS0618); this class implements it on purpose.
#pragma warning disable 618
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SocialPlatforms;
using UnityEngine.SocialPlatforms.Impl;
using Impl = UnityEngine.SocialPlatforms.Impl;

namespace Kruzic.GameSDK
{
    /// <summary>
    /// Kružić kao Unity <c>Social</c> platforma, pa postojeći kod sa <c>Social.localUser</c>,
    /// <c>Social.ReportScore</c> i <c>Social.LoadScores</c> radi bez izmena.
    /// Pozovite <c>KruzicSocialPlatform.Activate()</c> na početku igre.
    /// <list type="bullet">
    /// <item>localUser: Kružić nalog; Authenticate gostu nudi prijavu.</item>
    /// <item>Prijatelji: Kružić prijatelji.</item>
    /// <item>Leaderboard ID: polje iz šeme podataka igre sa leaderboardom (mora imati clientWrite za ReportScore).</item>
    /// <item>Dostignuća: dostignuća igre iz kontrolne table (ID je API naziv).</item>
    /// </list>
    /// </summary>
    public class KruzicSocialPlatform : ISocialPlatform
    {
        private const int FriendsScanLimit = 100;

        private readonly LocalUser _localUser = new LocalUser();
        private readonly HashSet<ILeaderboard> _loading = new HashSet<ILeaderboard>();

        private static KruzicProtocol Protocol => KruzicSDK.Instance.Protocol;

        /// <summary>Postavlja Kružić kao <c>Social.Active</c> i vraća ga.</summary>
        public static KruzicSocialPlatform Activate()
        {
            var platform = new KruzicSocialPlatform();
            Social.Active = platform;
            return platform;
        }

        public ILocalUser localUser => _localUser;

        #region Korisnik

        public void Authenticate(ILocalUser user, Action<bool> callback) =>
            Authenticate(user, (ok, _) => callback?.Invoke(ok));

        /// <summary>
        /// Prijavljen igrač: true. Gost: platforma nudi prijavu i callback dobija false;
        /// posle prijave platforma ponovo pokreće igru ili pošalje USER_CHANGED, pa pozovite Authenticate opet.
        /// </summary>
        public void Authenticate(ILocalUser user, Action<bool, string> callback)
        {
            Protocol.GetUserDetails((details, error) =>
            {
                if (!string.IsNullOrEmpty(details?.id))
                {
                    _localUser.SetUserID(details.id);
                    _localUser.SetUserName(details.name);
                    _localUser.SetState(UserState.Online);
                    _localUser.SetAuthenticated(true);
                    callback?.Invoke(true, null);
                    return;
                }
                _localUser.SetAuthenticated(false);
                if (error != null)
                {
                    callback?.Invoke(false, error);
                    return;
                }
                Protocol.RequestSignIn(new RequestSignInPayload(), (result, signInError) =>
                    callback?.Invoke(false, signInError ?? (result != null && result.shown ? "sign-in shown" : "not signed in")));
            });
        }

        public void LoadFriends(ILocalUser user, Action<bool> callback)
        {
            Protocol.GetFriends((friends, error) =>
            {
                if (error != null) Logger.Error($"LoadFriends failed: {error}");
                _localUser.SetFriends((friends ?? new Friend[0])
                    .Select(f => (IUserProfile)new UserProfile(f.username ?? f.id, f.id, true, UserState.Offline, null))
                    .ToArray());
                callback?.Invoke(error == null);
            });
        }

        // shortcut: the SDK can't look up arbitrary users, so only the local user and loaded friends resolve; add a lookup message if games need more
        public void LoadUsers(string[] userIDs, Action<IUserProfile[]> callback)
        {
            var known = new IUserProfile[] { _localUser }.Concat(_localUser.friends ?? new IUserProfile[0]);
            callback?.Invoke(known.Where(u => userIDs != null && Array.IndexOf(userIDs, u.id) >= 0).ToArray());
        }

        #endregion

        #region Leaderboard

        public ILeaderboard CreateLeaderboard() => new Leaderboard();

        /// <summary>
        /// Upisuje rezultat u polje <paramref name="board"/> samo ako je bolji od dosadašnjeg
        /// (po smeru leaderboarda). Rezultat šalje igra, pa ga platforma smatra neproverenim.
        /// </summary>
        public void ReportScore(long score, string board, Action<bool> callback)
        {
            Protocol.GetLeaderboard(new GetLeaderboardPayload { field = board, limit = 1 }, (result, error) =>
            {
                if (error != null)
                {
                    Logger.Error($"ReportScore failed: {error}");
                    callback?.Invoke(false);
                    return;
                }
                var mine = result?.userRank;
                var ascending = result?.fieldInfo?.leaderboardSort == "asc";
                if (mine != null && (ascending ? score >= mine.value : score <= mine.value))
                {
                    callback?.Invoke(true);
                    return;
                }
                Protocol.SetUserData(new SetUserDataPayload { key = board, value = score }, setError =>
                {
                    if (setError != null) Logger.Error($"ReportScore failed: {setError}");
                    callback?.Invoke(setError == null);
                });
            });
        }

        public void LoadScores(string leaderboardID, Action<IScore[]> callback)
        {
            Protocol.GetLeaderboard(new GetLeaderboardPayload { field = leaderboardID, limit = FriendsScanLimit }, (result, error) =>
            {
                if (error != null) Logger.Error($"LoadScores failed: {error}");
                callback?.Invoke(ToScores(leaderboardID, result));
            });
        }

        /// <summary>
        /// Puni <paramref name="board"/> po njegovom <c>range</c> (od 1). <c>UserScope.FriendsOnly</c> i
        /// <c>SetUserFilter</c> filtriraju prvih 100 mesta; ID-jevi u rezultatima su javni ID-jevi igrača.
        /// </summary>
        public void LoadScores(ILeaderboard board, Action<bool> callback)
        {
            var impl = board as Leaderboard;
            var filter = impl?.GetUserFilter();
            var friendsOnly = board.userScope == UserScope.FriendsOnly;
            var filtered = friendsOnly || (filter != null && filter.Length > 0);
            var payload = filtered
                ? new GetLeaderboardPayload { field = board.id, limit = FriendsScanLimit }
                : new GetLeaderboardPayload { field = board.id, offset = Math.Max(0, board.range.from - 1), limit = board.range.count > 0 ? board.range.count : 10 };

            _loading.Add(board);
            Protocol.GetLeaderboard(payload, (result, error) =>
            {
                _loading.Remove(board);
                if (error != null)
                {
                    Logger.Error($"LoadScores failed: {error}");
                    callback?.Invoke(false);
                    return;
                }
                var entries = result?.entries ?? new LeaderboardEntry[0];
                if (friendsOnly)
                {
                    // Leaderboard rows carry public ids, friends carry account ids: usernames are unique on both sides
                    var names = new HashSet<string>((_localUser.friends ?? new IUserProfile[0]).Select(f => f.userName));
                    if (!string.IsNullOrEmpty(_localUser.userName)) names.Add(_localUser.userName);
                    entries = entries.Where(e => e.username != null && names.Contains(e.username)).ToArray();
                }
                if (filter != null && filter.Length > 0)
                    entries = entries.Where(e => Array.IndexOf(filter, e.publicId.ToString()) >= 0).ToArray();

                if (impl != null)
                {
                    impl.SetScores(ToScores(board.id, entries));
                    impl.SetMaxRange((uint)Math.Max(0, result.total));
                    impl.SetTitle(result.fieldInfo?.displayName);
                    var mine = result.userRank;
                    impl.SetLocalUserScore(mine == null ? null
                        : new Score(board.id, (long)mine.value, _localUser.id, DateTime.MinValue, mine.formattedValue, mine.rank));
                }
                callback?.Invoke(true);
            });
        }

        public bool GetLoading(ILeaderboard board) => _loading.Contains(board);

        /// <summary>Kružić prikazuje leaderboard na stranici igre; u igri nema ugrađenog prozora.</summary>
        public void ShowLeaderboardUI() => Logger.Warning("ShowLeaderboardUI: not supported on Kružić, draw your own from LoadScores");

        private static IScore[] ToScores(string leaderboardID, LeaderboardResult result) =>
            ToScores(leaderboardID, result?.entries ?? new LeaderboardEntry[0]);

        private static IScore[] ToScores(string leaderboardID, LeaderboardEntry[] entries) =>
            entries.Select(e => (IScore)new Score(leaderboardID, (long)e.value, e.publicId.ToString(), DateTime.MinValue, e.formattedValue, e.rank)).ToArray();

        #endregion

        #region Dostignuća

        public IAchievement CreateAchievement() => new Impl.Achievement();

        /// <summary>
        /// <paramref name="progress"/> je procenat 0-100, kao u Unity-ju. Dostignuće sa ciljem dobija
        /// srazmeran napredak; bez cilja se otključava na 100. Obaveštenje o otključavanju prikazuje platforma.
        /// </summary>
        public void ReportProgress(string achievementID, double progress, Action<bool> callback)
        {
            Protocol.GetAchievements((result, error) =>
            {
                var achievement = result?.achievements?.FirstOrDefault(a => a.id == achievementID);
                if (achievement == null)
                {
                    Logger.Error($"ReportProgress failed: {error ?? "unknown achievement " + achievementID}");
                    callback?.Invoke(false);
                    return;
                }
                Action<AchievementUpdate, string> done = (update, updateError) =>
                {
                    if (updateError != null) Logger.Error($"ReportProgress failed: {updateError}");
                    callback?.Invoke(updateError == null);
                };
                if (achievement.target is int target)
                    Protocol.SetAchievementProgress(new SetAchievementProgressPayload
                    {
                        id = achievementID,
                        value = (float)Math.Round(Math.Min(progress, 100) / 100 * target),
                    }, done);
                else if (progress >= 100)
                    Protocol.UnlockAchievement(new UnlockAchievementPayload { id = achievementID }, done);
                else
                    callback?.Invoke(true);
            });
        }

        public void LoadAchievements(Action<IAchievement[]> callback)
        {
            LoadKruzicAchievements(list => callback?.Invoke(list.Select(a => (IAchievement)new Impl.Achievement(
                a.id,
                a.target is int target && target > 0 ? 100.0 * a.progress / target : a.unlockedAt != null ? 100 : 0,
                a.unlockedAt != null,
                a.hidden,
                ParseDate(a.unlockedAt))).ToArray()));
        }

        // shortcut: image stays null (iconUrl would need a UnityWebRequest download), add it if a game shows these icons
        public void LoadAchievementDescriptions(Action<IAchievementDescription[]> callback)
        {
            LoadKruzicAchievements(list => callback?.Invoke(list.Select(a => (IAchievementDescription)new AchievementDescription(
                a.id, a.name, null, a.description, a.description, a.hidden, a.points)).ToArray()));
        }

        /// <summary>Kružić prikazuje dostignuća na profilu i stranici igre; u igri nema ugrađenog prozora.</summary>
        public void ShowAchievementsUI() => Logger.Warning("ShowAchievementsUI: not supported on Kružić, draw your own from LoadAchievements");

        private static void LoadKruzicAchievements(Action<Achievement[]> callback)
        {
            Protocol.GetAchievements((result, error) =>
            {
                if (error != null) Logger.Error($"LoadAchievements failed: {error}");
                callback(result?.achievements ?? new Achievement[0]);
            });
        }

        private static DateTime ParseDate(string iso) =>
            iso != null && DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var date) ? date : DateTime.MinValue;

        #endregion
    }
}
