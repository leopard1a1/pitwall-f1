using PitWall.Contracts;
using PitWall.Engine;

namespace PitWall.Engine.Tests;

public sealed class TrackCatalogTests
{
    private static readonly string[] ExpectedF123Names =
    [
        "巴林国际赛道",
        "吉达滨海赛道",
        "阿尔伯特公园赛道",
        "巴库城市赛道",
        "迈阿密国际赛车场",
        "伊莫拉赛道",
        "摩纳哥赛道",
        "巴塞罗那-加泰罗尼亚赛道",
        "吉尔·维伦纽夫赛道",
        "红牛环",
        "银石赛道",
        "亨格罗林赛道",
        "斯帕-弗朗科尔尚赛道",
        "赞德沃特赛道",
        "蒙扎国家赛车场",
        "滨海湾街道赛道",
        "铃鹿国际赛车场",
        "卢赛尔国际赛道",
        "美洲赛道",
        "罗德里格斯兄弟赛道",
        "若泽·卡洛斯·帕塞赛道（英特拉格斯）",
        "拉斯维加斯大道赛道",
        "亚斯码头赛道",
        "上海国际赛车场",
        "保罗·里卡德赛道",
        "阿尔加维国际赛道",
    ];

    [Fact]
    public void F1_23_catalog_is_exactly_26_unique_tracks_with_three_additional_entries()
    {
        var tracks = TrackCatalog.For(GameTitle.F1_23);

        Assert.Equal(26, tracks.Count);
        Assert.Equal(ExpectedF123Names, tracks.Select(item => item.Name).ToArray());
        Assert.Equal(26, tracks.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(26, tracks.Select(item => item.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(Enumerable.Range(1, 26), tracks.Select(item => item.Order).ToArray());
        Assert.Equal(3, tracks.Count(item => item.IsAdditional));
        Assert.All(tracks.Take(23), item => Assert.Equal("赛历", item.TrackType));
        Assert.All(tracks.Skip(23), item => Assert.Equal("附加", item.TrackType));
        Assert.Equal(
            ["上海国际赛车场", "保罗·里卡德赛道", "阿尔加维国际赛道"],
            tracks.Where(item => item.IsAdditional).Select(item => item.Name).ToArray());
        Assert.DoesNotContain(tracks, item => item.Name.Contains("短", StringComparison.Ordinal) ||
                                              item.Name.Contains("反向", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_f1_23_track_has_searchable_aliases_and_explicit_fact_or_missing_state()
    {
        var tracks = TrackCatalog.For(GameTitle.F1_23);

        foreach (var track in tracks)
        {
            Assert.False(string.IsNullOrWhiteSpace(track.OriginalName));
            Assert.False(string.IsNullOrWhiteSpace(track.GrandPrix));
            Assert.False(string.IsNullOrWhiteSpace(track.Country));
            Assert.False(string.IsNullOrWhiteSpace(track.City));
            Assert.NotEmpty(track.Aliases);
            Assert.Contains(track.Facts, fact => fact.Key == "length" && fact.IsProvided && !fact.IsModelValue);
            Assert.Contains(track.Facts, fact => fact.Key == "turns" && fact.IsProvided && !fact.IsModelValue);
            Assert.Contains(track.Facts, fact => fact.Key == "standard_laps" && fact.IsProvided && !fact.IsModelValue);
            Assert.Contains(track.Facts, fact => fact.Key == "tyre_compounds" && !fact.IsProvided && fact.Value is null);
            Assert.Contains(track.Facts, fact => fact.Key == "lap_record" && !fact.IsProvided && fact.Value is null);
            Assert.Contains(track.Facts, fact => fact.Key == "pit_lane_loss" && !fact.IsProvided && fact.Value is null);
            Assert.All(track.Facts.Where(fact => fact.IsProvided), fact =>
            {
                Assert.False(string.IsNullOrWhiteSpace(fact.Source));
                Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            });
            Assert.All(track.Facts.Where(fact => !fact.IsProvided), fact =>
            {
                Assert.Null(fact.Value);
                Assert.Equal("未提供", fact.Source);
            });
        }
    }

    [Fact]
    public void All_26_tracks_have_complete_labelled_model_characteristics_for_G5()
    {
        var tracks = TrackCatalog.For(GameTitle.F1_23);

        foreach (var track in tracks)
        {
            Assert.True(track.CharacteristicsComplete);
            Assert.Equal(TrackCatalog.CharacteristicKeys, track.Characteristics.Select(item => item.Key).ToArray());
            Assert.Equal(12, track.Characteristics.Count);
            Assert.All(track.Characteristics, item =>
            {
                Assert.True(item.IsModelValue);
                Assert.False(string.IsNullOrWhiteSpace(item.Source));
                Assert.Contains("模型值", item.Note, StringComparison.Ordinal);
                Assert.InRange(item.Value, 0m, 100m);
            });
            var low = track.Characteristics.Single(item => item.Key == "low_speed_corners").Value;
            var mid = track.Characteristics.Single(item => item.Key == "mid_speed_corners").Value;
            var high = track.Characteristics.Single(item => item.Key == "high_speed_corners").Value;
            Assert.Equal(track.Turns, (int)(low + mid + high));
            Assert.True(track.Characteristics.Single(item => item.Key == "straights").Value > 0);
        }
    }

    [Fact]
    public void Baselines_require_verified_complete_21_item_values_and_none_are_enabled_today()
    {
        var tracks = TrackCatalog.For(GameTitle.F1_23);

        Assert.All(tracks, track =>
        {
            Assert.Null(track.DryBaseline);
            Assert.Null(track.WetBaseline);
            Assert.Equal("暂无经核对的干地基准", track.DryBaselineNote);
            Assert.Equal("暂无经核对的湿地基准", track.WetBaselineNote);
            Assert.Null(TrackCatalog.UsableBaseline(track, wet: false));
            Assert.Null(TrackCatalog.UsableBaseline(track, wet: true));
        });
        Assert.Equal(0, tracks.Count(track => TrackCatalog.UsableBaseline(track, false) is not null));
        Assert.Equal(0, tracks.Count(track => TrackCatalog.UsableBaseline(track, true) is not null));

        var f1_23 = GameCatalog.For(GameTitle.F1_23);
        var complete = f1_23.Parameters.ToDictionary(
            item => item.Parameter.ToString(),
            item => item.Minimum + item.Step);
        var unverified = new TrackBaselineDefinition(
            "Dry", "未核对样例", "测试", "未核对", null, complete, Verified: false);
        var incomplete = new TrackBaselineDefinition(
            "Dry", "缺项样例", "测试", "缺项", null,
            new Dictionary<string, decimal> { ["FrontWing"] = 1m }, Verified: true);
        var verified = new TrackBaselineDefinition(
            "Dry", "已核对完整样例", "测试", "完整合法", null, complete, Verified: true);

        var baseTrack = tracks[0];
        Assert.Null(TrackCatalog.UsableBaseline(baseTrack with { DryBaseline = unverified }, false));
        Assert.Null(TrackCatalog.UsableBaseline(baseTrack with { DryBaseline = incomplete }, false));
        var usable = TrackCatalog.UsableBaseline(baseTrack with { DryBaseline = verified }, false);
        Assert.NotNull(usable);
        Assert.Equal(21, usable!.Values.Count);
    }

    [Fact]
    public void Other_games_keep_the_legacy_six_name_list_and_do_not_inherit_the_f1_23_catalog()
    {
        var expected = new[]
        {
            "巴林国际赛道",
            "上海国际赛车场",
            "银石",
            "蒙扎",
            "新加坡滨海湾",
            "未收录测试赛道",
        };

        foreach (var game in new[] { GameTitle.F1_24, GameTitle.F1_25 })
        {
            var tracks = TrackCatalog.For(game);
            Assert.Equal(expected, tracks.Select(item => item.Name).ToArray());
            Assert.All(tracks, item =>
            {
                Assert.False(item.IsAdditional);
                Assert.Null(item.LengthMetres);
                Assert.Empty(item.Characteristics);
                Assert.False(item.CharacteristicsComplete);
                Assert.Null(item.DryBaseline);
                Assert.Null(item.WetBaseline);
            });
            Assert.DoesNotContain(tracks, item => item.Name == "吉达滨海赛道");
            Assert.DoesNotContain(tracks, item => item.Name == "保罗·里卡德赛道");
            Assert.Equal("legacy-tracks/1", TrackCatalog.VersionFor(game));
            Assert.True(TrackCatalog.IsCatalogTrack(game, "未收录测试赛道"));
            Assert.False(TrackCatalog.IsCatalogTrack(game, "吉达滨海赛道"));
        }

        Assert.Equal("f1-23-tracks/1", TrackCatalog.VersionFor(GameTitle.F1_23));
        Assert.True(TrackCatalog.IsCatalogTrack(GameTitle.F1_23, "上海国际赛车场"));
        Assert.False(TrackCatalog.IsCatalogTrack(GameTitle.F1_23, "未收录测试赛道"));
    }
}
