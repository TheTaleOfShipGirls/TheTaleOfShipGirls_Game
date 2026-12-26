using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;

namespace Maritime.Simulation;

/// <summary>Closes the days of the economy, says who hears of it, and what an office may read of a station.</summary>
internal sealed class SupplyRules(Scenario scenario, Offices offices, PeopleRules people, NewsRules news)
{
    private readonly bool closesDays = scenario.Details?.Economy is not null;

    public CampaignState Begin(CampaignState state) => !closesDays ? state : Remember(state) with
    {
        Schedule = state.Schedule.Add(new(SimTime.MinutesPerDay), Phase.DayEnd, "", new DayDue())
    };

    /// <summary>After arrivals and losses and before orders, in the first minute of the next day.</summary>
    public CampaignState Close(CampaignState state, SimTime now)
    {
        var day = History.DayOf(now);
        var (stores, entries) = state.Stores.CloseDay(day);
        var (daybook, begun, ended) = state.Daybook.After(day, entries, stores.Rules.WorkGood);
        state = Remember(state with { Stores = stores, Daybook = daybook, Schedule = state.Schedule.Add(now.Plus(SimTime.MinutesPerDay), Phase.DayEnd, "", new DayDue()) });
        foreach (var (trouble, missing) in begun)
            state = Tell(state, now, EventKind.ShortageBegan, trouble, new() { Station = trouble.Station, Good = trouble.Good, Missing = missing == 0 ? null : missing });
        foreach (var trouble in ended)
            state = Tell(state, now, EventKind.ShortageEnded, trouble, new() { Station = trouble.Station, Good = trouble.Good, Days = day - trouble.Since });
        return state;
    }

    /// <summary>The station's office and the leader's, with whoever holds them.</summary>
    private CampaignState Tell(CampaignState state, SimTime now, EventKind kind, Trouble trouble, EventFacts facts) => people.Record(state, now, kind, null, null, facts,
        [.. people.Desks(state, trouble.Code, offices.PostOf(trouble.Station), Offices.LeaderOf(offices.GovernmentOf(new StationId(trouble.Station))))]);

    /// <summary>Only news that take time need a closing.</summary>
    private CampaignState Remember(CampaignState state) => news.Delay == 0 ? state : state with
    {
        Daybook = state.Daybook.With(new(state.Stores.Day, state.Stores.Stations.ToImmutableSortedDictionary(x => x.Key, x => x.Value.Stock), state.Daybook.Troubles))
    };

    // Asking

    /// <summary>What the leader's office or the station's own reads. Null for anyone else.</summary>
    public StationReading? Read(CampaignState state, string reader, StationId station)
    {
        if (!state.Stores.Stations.TryGetValue(station, out var present) || offices.Find(reader) is not { } office || offices.GovernmentOf(station) != office.Government
            || !(office.Kind == OfficeKind.Leader || office.Kind == OfficeKind.Station && office.Of == station.Value)) return null;
        var isPresent = news.Delay == 0 || office.Kind == OfficeKind.Station || people.HolderOf(state, reader) is { } person && IsThere(state, person, station);
        var (stock, day, troubles) = (present.Stock, state.Stores.Day, state.Daybook.Troubles);
        if (!isPresent)
        {
            (stock, var closing) = (Told(state, office.Government)[station], LastHeard(state));
            if (closing is not null) (day, troubles) = (closing.Day, closing.Troubles);
        }
        var figures = state.Stores.Rules.Stations[station];
        return new(station, closesDays ? day : null, isPresent,
            [.. stock.Select(x => new GoodReading(x.Key, x.Value, present.Reserve[x.Key], closesDays ? figures.Full[x.Key] : null, figures.Makes.GetValueOrDefault(x.Key), figures.Uses.GetValueOrDefault(x.Key)))],
            [.. troubles.Where(x => x.Station == station.Value).Select(x => new TroubleReading(x.Code, x.Good, x.Since))]);
    }

    /// <summary>
    /// The stocks as this person has to take them. Where she is not herself, she knows of her government's stations what its
    /// leader's office has been told, or a look-ahead would show her a sailing that is still news to come.
    /// </summary>
    public CampaignState AsKnownTo(CampaignState state, string? person)
    {
        if (news.Delay == 0 || person is null) return state;
        var told = Told(state, offices.Find(person)!.Government).Where(x => !IsThere(state, person, x.Key));
        return state with { Stores = told.Aggregate(state.Stores, (stores, x) => stores.WithStock(x.Key, x.Value)) };
    }

    /// <summary>She sees the stock, or holds the office that keeps it.</summary>
    private bool IsThere(CampaignState state, string person, StationId station) =>
        news.StationOf(state, person) == station.Value || state.Posts.HolderOf(offices, offices.PostOf(station.Value)) == person;

    /// <summary>The newest closing whose news have arrived everywhere.</summary>
    private Closing? LastHeard(CampaignState state) =>
        state.Daybook.Closings.LastOrDefault(x => x.Day == 0 || x.Day * SimTime.MinutesPerDay + news.Delay <= state.Schedule.Now.Minutes);

    /// <summary>By station of a government: the last closing that its leader's office has heard of, or the start, and what the last sailing since then left, if it has read of that.</summary>
    private Dictionary<StationId, ImmutableSortedDictionary<string, long>> Told(CampaignState state, string government)
    {
        var closing = LastHeard(state);
        var from = (closing?.Day ?? 0) * SimTime.MinutesPerDay;
        var stocks = state.Stores.Stations.Keys.Where(x => offices.GovernmentOf(x) == government)
            .ToDictionary(x => x, x => closing?.Stock[x] ?? state.Stores.Rules.Stations[x].Opening);
        // Nothing but a sailing changes a stock during a day, so of two in one minute the later one left less.
        foreach (var left in state.Knowledge.Of(Offices.LeaderOf(government)).Select(x => state.Events[x.Event]).Where(x => x.Kind == EventKind.Departed && x.Time.Minutes >= from)
            .GroupBy(x => x.Facts.From!).Select(x => x.OrderBy(sailed => sailed.Time).ThenByDescending(sailed => sailed.Facts.FuelLeft).Last().Facts))
            stocks[new(left.From!)] = stocks[new(left.From!)].SetItem(state.Stores.ShipGood, left.FuelLeft!.Value);
        return stocks;
    }

    // Loading

    /// <summary>Whether a loaded state is one that the days could have left.</summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var (today, daybook, rules) = (History.DayOf(now), state.Daybook, state.Stores.Rules);
        var due = state.Schedule.Pending.Where(x => x.Value is DayDue).Select(x => x.Key.Time.Minutes).ToList();
        var shortages = state.Events.All.Where(x => x.Kind is EventKind.ShortageBegan or EventKind.ShortageEnded).ToList();
        if (!closesDays) return state.Stores.Day == 0 && due.Count == 0 && daybook is { Troubles.IsEmpty: true, Closings.IsEmpty: true } && shortages.Count == 0;
        return state.Stores.Day == today && due.SequenceEqual([(today + 1) * SimTime.MinutesPerDay])
            && AreTroubles(daybook.Troubles, today)
            && daybook.Closings.Select(x => x.Day).SequenceEqual(news.Delay == 0 ? [] : today == 0 ? [0L] : [today - 1, today])
            && daybook.Closings.All(x => x.Stock.Keys.SequenceEqual(rules.Stations.Keys) && x.Stock.Values.All(stock => stock.Keys.SequenceEqual(rules.Goods) && stock.Values.All(amount => amount >= 0))
                && AreTroubles(x.Troubles, x.Day))
            && (daybook.Closings.IsEmpty || daybook.Closings[^1].Troubles.SequenceEqual(daybook.Troubles))
            && shortages.All(x => x.Facts is { Station: { } station, Good: { } good } && rules.Stations.ContainsKey(new(station)) && rules.Goods.Contains(good) && x.Time.Minutes % SimTime.MinutesPerDay == 0)
            // Every trouble has its beginning in the record, as far as it is kept.
            && daybook.Troubles.Where(x => x.Since >= state.Events.Since).All(x => shortages.Any(began => began.Kind == EventKind.ShortageBegan
                && began.Time.Minutes == x.Since * SimTime.MinutesPerDay && began.Facts.Station == x.Station && began.Facts.Good == x.Good));

        bool AreTroubles(ImmutableList<Trouble> troubles, long day) => troubles.All(x => Daybook.IsTrouble(x.Code) && x.Since >= 1 && x.Since <= day
            && rules.Stations.TryGetValue(new(x.Station), out var station) && (x.Code switch
            {
                EconomyCodes.Short => station.Uses.ContainsKey(x.Good),
                EconomyCodes.WorksWaiting => station.WorksPerDay > 0 && x.Good == rules.Works!.Input,
                _ => state.Stores.Stations[new(x.Station)].Job is { } job && rules.Hulls[job.Hull].Material == x.Good
            }));
    }
}
