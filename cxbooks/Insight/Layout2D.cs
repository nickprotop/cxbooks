namespace Cxbooks.Insight;

/// <summary>Places things on a plane so that alike things are near each other (the t-SNE method).</summary>
public static class Layout2D
{
    private const double Neighbours = 12;
    private const int Rounds = 700;
    private const int PullRounds = 150;
    private const double Pull = 12;
    private const int Seed = 4;

    /// <summary>A place between zero and one for each row of <paramref name="alike"/>. The same input gives the same places.</summary>
    public static (double X, double Y)[] Place(float[][] alike)
    {
        int n = alike.Length;
        if (n == 0) return [];
        if (n < 4) return [.. Enumerable.Range(0, n).Select(i => ((i + 1.0) / (n + 1), 0.5))];

        var wanted = Wanted(alike);
        var random = new Random(Seed);
        double[] x = Start(), y = Start(), speedX = new double[n], speedY = new double[n], pushX = new double[n], pushY = new double[n];
        double[] Start() => [.. Enumerable.Range(0, n).Select(_ => (random.NextDouble() - 0.5) * 0.02)];
        var near = new double[n][];
        for (int i = 0; i < n; i++) near[i] = new double[n];
        var sums = new double[n];
        double step = Math.Max(20, n / 12.0);

        for (int round = 0; round < Rounds; round++)
        {
            Parallel.For(0, n, i =>
            {
                double sum = 0;
                for (int j = 0; j < n; j++)
                {
                    double dx = x[i] - x[j], dy = y[i] - y[j];
                    near[i][j] = i == j ? 0 : 1 / (1 + dx * dx + dy * dy);
                    sum += near[i][j];
                }
                sums[i] = sum;
            });
            double all = Math.Max(1e-12, sums.Sum()), pull = round < PullRounds ? Pull : 1, keep = round < PullRounds ? 0.5 : 0.8;
            Parallel.For(0, n, i =>
            {
                double gx = 0, gy = 0;
                for (int j = 0; j < n; j++)
                {
                    double force = (pull * wanted[i][j] - near[i][j] / all) * near[i][j];
                    gx += force * (x[i] - x[j]);
                    gy += force * (y[i] - y[j]);
                }
                pushX[i] = gx;
                pushY[i] = gy;
            });
            for (int i = 0; i < n; i++)
            {
                speedX[i] = keep * speedX[i] - 4 * step * pushX[i];
                speedY[i] = keep * speedY[i] - 4 * step * pushY[i];
                x[i] += speedX[i];
                y[i] += speedY[i];
            }
        }
        double[] fx = Fit(x), fy = Fit(y);
        return [.. Enumerable.Range(0, n).Select(i => (fx[i], fy[i]))];
    }

    /// <summary>For each pair, how much it should be together: every row picks about the same number of neighbours.</summary>
    private static double[][] Wanted(float[][] alike)
    {
        const int Halvings = 40;
        int n = alike.Length;
        double goal = Math.Log(Math.Min(Neighbours, (n - 1) / 2.0));
        var rows = new double[n][];
        Parallel.For(0, n, i =>
        {
            var far = Enumerable.Range(0, n).Select(j => Math.Max(0, 2 - 2.0 * alike[i][j])).ToArray();
            double nearest = Enumerable.Range(0, n).Where(j => j != i).Min(j => far[j]), low = 1e-3, high = 1e5;
            var row = new double[n];
            for (int k = 0; k < Halvings; k++)
            {
                double sharp = Math.Sqrt(low * high), sum = 0, entropy = 0;
                for (int j = 0; j < n; j++) sum += row[j] = j == i ? 0 : Math.Exp(-(far[j] - nearest) * sharp);
                for (int j = 0; j < n; j++)
                {
                    row[j] /= sum;
                    if (row[j] > 0) entropy -= row[j] * Math.Log(row[j]);
                }
                if (entropy > goal) low = sharp; else high = sharp;
            }
            rows[i] = row;
        });
        var both = new double[n][];
        for (int i = 0; i < n; i++) both[i] = [.. Enumerable.Range(0, n).Select(j => (rows[i][j] + rows[j][i]) / (2 * n))];
        return both;
    }

    /// <summary>Spreads values over zero to one. The few furthest ones go to the edge, or they would press the rest together.</summary>
    private static double[] Fit(double[] values)
    {
        const double Cut = 0.01;
        var sorted = values.Order().ToArray();
        double low = sorted[(int)(Cut * (sorted.Length - 1))], high = sorted[(int)((1 - Cut) * (sorted.Length - 1))];
        return [.. values.Select(value => high <= low ? 0.5 : Math.Clamp((value - low) / (high - low), 0, 1))];
    }
}
