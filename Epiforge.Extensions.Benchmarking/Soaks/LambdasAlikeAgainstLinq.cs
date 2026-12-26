namespace Epiforge.Extensions.Expressions.Tests.Observable;

public partial class LambdasAlikeAgainstLinq
{
    [Soak]
    [DataRow(false, 512, 4)]
    [DataRow(true, 512, 4)]
    public void EachYieldsWhatItYieldsCompiledOnSeveralThreads(bool observesElementsDirectly, int kept, int threadCount) =>
        EachYieldsWhatItYieldsCompiled(observesElementsDirectly, kept, threadCount);
}
