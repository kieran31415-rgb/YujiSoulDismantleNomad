namespace InfinityNomad
{
    internal static class Probe
    {
        internal static int Count(UnityEngine.ParticleSystem ps)
        {
            return ps ? ps.particleCount : 0;
        }
    }
}
