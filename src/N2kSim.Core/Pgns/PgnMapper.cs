using N2kSim.Core.Logs;

namespace N2kSim.Core.Pgns;

/// <summary>
/// Translates a freshly-applied <see cref="LogRecord"/> plus accumulated <see cref="ChannelState"/>
/// into the ordered set of NMEA 2000 messages to emit. A PGN is only produced when at least one of
/// its source channels is present in the current record (fresh) and every required input is known.
/// </summary>
public static class PgnMapper
{
    public static IEnumerable<N2kMessage> Map(LogRecord record, ChannelState state, byte sid = 0xFF, bool includeSystemTime = false)
    {
        bool Fresh(int ch) => record.Values.ContainsKey(ch);
        double V(int ch) => state.Get(ch) ?? double.NaN;
        bool Has(int ch) => state.Get(ch) is not null;

        if (includeSystemTime && Fresh(Channels.Utc) && state.Utc is { } utc)
            yield return Pgn126992SystemTime.Create(utc, sid);

        if (Fresh(Channels.Bsp) && Has(Channels.Bsp))
            yield return Pgn128259Speed.Create(V(Channels.Bsp), sid);

        if (Fresh(Channels.Hdg) && Has(Channels.Hdg))
            yield return Pgn127250Heading.Create(V(Channels.Hdg), sid);

        if ((Fresh(Channels.Lat) || Fresh(Channels.Lon)) && Has(Channels.Lat) && Has(Channels.Lon))
            yield return Pgn129025Position.Create(V(Channels.Lat), V(Channels.Lon));

        if ((Fresh(Channels.Cog) || Fresh(Channels.Sog)) && Has(Channels.Cog) && Has(Channels.Sog))
            yield return Pgn129026CogSog.Create(V(Channels.Cog), V(Channels.Sog), sid);

        if ((Fresh(Channels.Awa) || Fresh(Channels.Aws)) && Has(Channels.Awa) && Has(Channels.Aws))
            yield return Pgn130306Wind.Create(V(Channels.Aws), V(Channels.Awa), WindReference.Apparent, sid);

        if ((Fresh(Channels.Twa) || Fresh(Channels.Tws)) && Has(Channels.Twa) && Has(Channels.Tws))
            yield return Pgn130306Wind.Create(V(Channels.Tws), V(Channels.Twa), WindReference.TrueBoatReferenced, sid);

        if (Fresh(Channels.Depth) && Has(Channels.Depth))
            yield return Pgn128267Depth.Create(V(Channels.Depth), sid);

        if ((Fresh(Channels.Heel) || Fresh(Channels.Trim)) && (Has(Channels.Heel) || Has(Channels.Trim)))
            yield return Pgn127257Attitude.Create(state.Get(Channels.Trim) ?? 0.0, state.Get(Channels.Heel) ?? 0.0, sid);

        if (Fresh(Channels.Rudder) && Has(Channels.Rudder))
            yield return Pgn127245Rudder.Create(V(Channels.Rudder));

        if (Fresh(Channels.Rot) && Has(Channels.Rot))
            yield return Pgn127251RateOfTurn.Create(V(Channels.Rot), sid);

        if (Fresh(Channels.SeaTemp) && Has(Channels.SeaTemp))
            yield return Pgn130316Temperature.Create(V(Channels.SeaTemp), sid);
    }
}
