switch (args)
{
    case ["edits", var seed, var races]:
        return RandomEdits.Run(int.Parse(seed), int.Parse(races));
    case ["answers", var seed, var seeds]:
        return RandomAnswers.Run(int.Parse(seed), int.Parse(seeds));
    case ["own", var seed, var rounds]:
        return ListsOfTheirOwn.Run(int.Parse(seed), int.Parse(rounds));
    case ["chains", var seed, var seeds]:
        return RandomChains.Run(int.Parse(seed), int.Parse(seeds));
    case ["leases", var seed, var seeds, .. var alone]:
        return RandomLeases.Run(int.Parse(seed), int.Parse(seeds), alone is ["alone"]);
    case ["crossings", var seed, var seeds]:
        return RandomCrossings.Run(int.Parse(seed), int.Parse(seeds));
    case ["leavings", var seed, var seeds]:
        return RandomLeavings.Run(int.Parse(seed), int.Parse(seeds));
    case ["belongings", var seed, var seeds]:
        return RandomBelongings.Run(int.Parse(seed), int.Parse(seeds));
    case ["equals", var seed, var seeds]:
        return RandomEquals.Run(int.Parse(seed), int.Parse(seeds));
    case ["values", var seed, var seeds]:
        return RandomValues.Run(int.Parse(seed), int.Parse(seeds));
    case ["keys", var seed, var seeds]:
        return RandomKeys.Run(int.Parse(seed), int.Parse(seeds));
    case ["groups", var seed, var seeds]:
        return RandomGroups.Run(int.Parse(seed), int.Parse(seeds));
    case ["paths", var seed, var networks]:
        return RandomPaths.Run(int.Parse(seed), int.Parse(networks));
    case ["lambdas", var seed, var seeds]:
        return RandomLambdas.Run(int.Parse(seed), int.Parse(seeds));
    case ["makings", var seed, var seeds, .. var only]:
        return RandomMakings.Run(int.Parse(seed), int.Parse(seeds), only.Length > 0 ? only[0] : null);
    case ["anew", var seed, var seeds]:
        return RandomAnew.Run(int.Parse(seed), int.Parse(seeds));
    case ["written", var seed, var seeds]:
        return RandomWritten.Run(int.Parse(seed), int.Parse(seeds));
    case ["twins", var seed, var seeds]:
        return RandomTwins.Run(int.Parse(seed), int.Parse(seeds));
    case ["copies", var rounds]:
        return TwoThreads.Run(int.Parse(rounds));
    case ["threads", var rounds]:
        try
        {
            return ManyThreads.Run(int.Parse(rounds));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"failed: {ex.GetBaseException()}");
            return 1;
        }
    case ["soak", var minutes, var log]:
        return Soak.Run(double.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture), log);
    case ["bytes"]:
        BytesHeld.Report();
        return 0;
    case ["waiting"]:
        return LooksWhileWaiting.Report();
    default:
        Console.WriteLine("answers <first seed> <seeds> | chains <first seed> <seeds> | leases <first seed> <seeds> [alone] | edits <first seed> <races> | crossings <first seed> <seeds> | leavings <first seed> <seeds> | belongings <first seed> <seeds> | keys <first seed> <seeds> | groups <first seed> <seeds> | paths <first seed> <networks> | lambdas <first seed> <seeds> | makings <first seed> <seeds> | twins <first seed> <seeds> | own <first seed> <rounds> | copies <rounds> | threads <rounds> | bytes | waiting | soak <minutes> <log file>");
        return 2;
}
