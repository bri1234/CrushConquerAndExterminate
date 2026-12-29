namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Retains the best validation epoch together with its matching Adam moments.</summary>
internal sealed record AdamState(double[] Weights, double[] First, double[] Second, int Step, int Epoch,
    int Seed, double Rate, double Loss);

/// <summary>Fits both layers of the tanh ranking network using paired logistic loss.</summary>
internal static class CombatAdam
{
    /// <summary>Computes loss on held-out comparisons without adjusting for the critic.</summary>
    internal static double Loss(double[] weights, int width, Preference[] pairs) => pairs.Average(p =>
        Math.Abs(p.Return) * Math.Log(1 + Math.Exp(Math.Clamp(Math.Sign(p.Return) *
            (DenseRankingNetwork.Score(weights, width, p.Second, []) -
             DenseRankingNetwork.Score(weights, width, p.First, [])), -40, 40))));

    /// <summary>Retains both kinds of successes in every mini-batch where possible.</summary>
    internal static AdamState Fit(double[] start, int width, Preference[] pairs, Preference[] validation,
        int seed, CancellationToken token)
    {
        if (pairs.Length == 0 || validation.Length == 0) throw new InvalidDataException("Empty combat split.");
        var weights = start.ToArray();
        var first = new double[start.Length];
        var second = new double[start.Length];
        var gradient = new double[start.Length];
        var left = new double[width];
        var right = new double[width];
        var successes = pairs.Where(p => p.Return > 0).ToArray();
        var order = pairs.ToArray();
        int step = 0, stale = 0;
        double rate = .002;
        AdamState? best = null;
        for (int epoch = 0; epoch < 40; epoch++)
        {
            token.ThrowIfCancellationRequested();
            var random = new Random(seed + epoch);
            pairs.CopyTo(order, 0);
            random.Shuffle(order);
            for (int i = 0; i < order.Length; i += 16)
            {
                Array.Clear(gradient);
                int count = Math.Min(16, order.Length - i);
                bool hasSuccess = false;
                for (int j = 0; j < count; j++)
                {
                    hasSuccess |= order[i + j].Return > 0;
                    Accumulate(order[i + j], epoch);
                }
                if (!hasSuccess && successes.Length > 0)
                {
                    Accumulate(successes[random.Next(successes.Length)], epoch);
                    count++;
                }
                step++;
                double correction1 = 1 - Math.Pow(.9, step);
                double correction2 = 1 - Math.Pow(.999, step);
                for (int k = 0; k < weights.Length; k++)
                {
                    double g = gradient[k] / count;
                    first[k] = .9 * first[k] + .1 * g;
                    second[k] = .999 * second[k] + .001 * g * g;
                    weights[k] -= rate * (first[k] / correction1) / (Math.Sqrt(second[k] / correction2) + 1e-8);
                }
            }
            double loss = Loss(weights, width, validation);
            if (best == null || loss < best.Loss - 1e-7)
            {
                best = new(weights.ToArray(), first.ToArray(), second.ToArray(), step, epoch + 1, seed, rate, loss);
                stale = 0;
            }
            else if (++stale == 4) rate *= .4;
            if (stale >= 9 && epoch >= 12) break;
        }
        return best!;

        /// <summary>Recomputes activations at current weights for every pair.</summary>
        void Accumulate(Preference p, int epoch)
        {
            double sign = Math.Sign(p.Return);
            double diff = DenseRankingNetwork.Score(weights, width, p.First, left)
                - DenseRankingNetwork.Score(weights, width, p.Second, right);
            double confidence = epoch < 8 ? .25 : Math.Clamp((p.Return - p.Baseline) * sign, 0, 1);
            double delta = -sign * confidence / (1 + Math.Exp(Math.Clamp(sign * diff, -40, 40)));
            Backward(p.First, left, delta);
            Backward(p.Second, right, -delta);
        }

        /// <summary>Backpropagates through output, tanh, bias and all inputs.</summary>
        void Backward(double[] x, double[] activation, double delta)
        {
            int output = weights.Length - width;
            for (int h = 0; h < width; h++)
            {
                double y = activation[h];
                gradient[output + h] += delta * y;
                double change = delta * weights[output + h] * (1 - y * y);
                int offset = h * (x.Length + 1);
                for (int j = 0; j < x.Length; j++) gradient[offset + j] += change * x[j];
                gradient[offset + x.Length] += change;
            }
        }
    }
}
