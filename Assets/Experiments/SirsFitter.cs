using System;

/// <summary>
/// Аппроксимация эпидемиологических кривых (S, I, R) системой SIRS:
///   dS/dt = -beta*S*I/N + delta*R
///   dI/dt =  beta*S*I/N - gamma*I
///   dR/dt =  gamma*I     - delta*R
/// Подбор beta, gamma (и delta, если fitDelta = true) методом Нелдера–Мида.
/// Параметры ищутся в логарифмической шкале, поэтому всегда положительные.
/// Единицы измерения: 1/единица времени вашей симуляции (если время в секундах — то 1/с).
/// </summary>
public static class SirsFitter
{
    public class Result
    {
        public double beta, gamma, delta;
        public double rmse;        // среднеквадратичная ошибка, доля от N
        public double r2;          // коэффициент детерминации (1.0 — идеальное совпадение)
        public int iterations;     // число итераций оптимизатора
        public bool converged;     // сошелся ли метод
    }

    public static Result Fit(float[] t, float[] S, float[] I, float[] R,
                             bool fitDelta,
                             double beta0 = 0.5, double gamma0 = 0.1, double delta0 = 0.05,
                             int maxIterations = 2000)
    {
        var res = new Result();
        int n = t.Length;
        if (n < 5)
        {
            res.beta = res.gamma = res.delta = double.NaN;
            res.rmse = res.r2 = double.NaN;
            return res;
        }

        double N = S[0] + I[0] + R[0];

        // Средние значения для расчёта R²
        double meanS = 0, meanI = 0, meanR = 0;
        for (int k = 0; k < n; k++) { meanS += S[k]; meanI += I[k]; meanR += R[k]; }
        meanS /= n; meanI /= n; meanR /= n;
        double sst = 0;
        for (int k = 0; k < n; k++)
        {
            sst += (S[k] - meanS) * (S[k] - meanS)
                 + (I[k] - meanI) * (I[k] - meanI)
                 + (R[k] - meanR) * (R[k] - meanR);
        }

        // Целевая функция: сумма квадратов отклонений интегрированной модели от данных
        Func<double[], double> objective = x =>
        {
            double beta = Math.Exp(x[0]);
            double gamma = Math.Exp(x[1]);
            double delta = fitDelta ? Math.Exp(x[2]) : 0.0;

            double s = S[0] / N, i = I[0] / N, r = R[0] / N;
            double sse = 0;
            for (int k = 1; k < n; k++)
            {
                double h = t[k] - t[k - 1];
                if (h <= 0) continue;
                // Шаг Рунге–Кутты 4-го порядка
                double k1s = -beta * s * i + delta * r;
                double k1i = beta * s * i - gamma * i;
                double k1r = gamma * i - delta * r;

                double s2 = s + 0.5 * h * k1s, i2 = i + 0.5 * h * k1i, r2 = r + 0.5 * h * k1r;
                double k2s = -beta * s2 * i2 + delta * r2;
                double k2i = beta * s2 * i2 - gamma * i2;
                double k2r = gamma * i2 - delta * r2;

                double s3 = s + 0.5 * h * k2s, i3 = i + 0.5 * h * k2i, r3 = r + 0.5 * h * k2r;
                double k3s = -beta * s3 * i3 + delta * r3;
                double k3i = beta * s3 * i3 - gamma * i3;
                double k3r = gamma * i3 - delta * r3;

                double s4 = s + h * k3s, i4 = i + h * k3i, r4 = r + h * k3r;
                double k4s = -beta * s4 * i4 + delta * r4;
                double k4i = beta * s4 * i4 - gamma * i4;
                double k4r = gamma * i4 - delta * r4;

                s += h / 6.0 * (k1s + 2 * k2s + 2 * k3s + k4s);
                i += h / 6.0 * (k1i + 2 * k2i + 2 * k3i + k4i);
                r += h / 6.0 * (k1r + 2 * k2r + 2 * k3r + k4r);

                double dS = s * N - S[k];
                double dI = i * N - I[k];
                double dR = r * N - R[k];
                sse += dS * dS + dI * dI + dR * dR;
            }
            return sse;
        };

        int dim = fitDelta ? 3 : 2;
        double[] x0 = new double[dim];
        x0[0] = Math.Log(Math.Max(beta0, 1e-6));
        x0[1] = Math.Log(Math.Max(gamma0, 1e-6));
        if (fitDelta) x0[2] = Math.Log(Math.Max(delta0, 1e-6));

        double fBest;
        double[] xBest = NelderMead(objective, x0, 1.0, maxIterations, 1e-10, out fBest, out res.iterations, out res.converged);

        res.beta = Math.Exp(xBest[0]);
        res.gamma = Math.Exp(xBest[1]);
        res.delta = fitDelta ? Math.Exp(xBest[2]) : 0.0;
        res.rmse = Math.Sqrt(fBest / (3.0 * n)) / N;
        res.r2 = (sst > 0) ? 1.0 - fBest / sst : 0.0;
        return res;
    }

    /// <summary>Классический симплекс-метод Нелдера–Мида (без ограничений).</summary>
    static double[] NelderMead(Func<double[], double> f, double[] x0, double step,
                               int maxIter, double tol, out double fBest,
                               out int iterationsUsed, out bool converged)
    {
        int n = x0.Length;
        int m = n + 1;
        double[][] simplex = new double[m][];
        double[] fv = new double[m];
        simplex[0] = (double[])x0.Clone();
        fv[0] = f(simplex[0]);
        for (int i = 0; i < n; i++)
        {
            simplex[i + 1] = (double[])x0.Clone();
            simplex[i + 1][i] += step;
            fv[i + 1] = f(simplex[i + 1]);
        }

        const double alpha = 1.0, gamma = 2.0, rho = 0.5, sigma = 0.5;
        converged = false;
        int iter = 0;

        for (; iter < maxIter; iter++)
        {
            // Сортировка вершин по значению функции
            int[] order = new int[m];
            for (int i = 0; i < m; i++) order[i] = i;
            Array.Sort(order, (a, b) => fv[a].CompareTo(fv[b]));

            double[][] sx = new double[m][];
            double[] fs = new double[m];
            for (int i = 0; i < m; i++) { sx[i] = simplex[order[i]]; fs[i] = fv[order[i]]; }
            simplex = sx; fv = fs;

            // Критерий остановки: разброс значений функции по вершинам
            double fMean = 0;
            for (int i = 0; i < m; i++) fMean += fv[i];
            fMean /= m;
            double fSpread = 0;
            for (int i = 0; i < m; i++) fSpread += (fv[i] - fMean) * (fv[i] - fMean);
            fSpread = Math.Sqrt(fSpread / m);
            if (fSpread < tol) { converged = true; break; }

            // Центроид лучших n вершин
            double[] centroid = new double[n];
            for (int i = 0; i < n; i++)
            {
                double c = 0;
                for (int j = 0; j < n; j++) c += simplex[j][i];
                centroid[i] = c / n;
            }

            // Отражение
            double[] xr = new double[n];
            for (int i = 0; i < n; i++) xr[i] = centroid[i] + alpha * (centroid[i] - simplex[n][i]);
            double fr = f(xr);

            if (fr < fv[0])
            {
                // Растяжение
                double[] xe = new double[n];
                for (int i = 0; i < n; i++) xe[i] = centroid[i] + gamma * (xr[i] - centroid[i]);
                double fe = f(xe);
                if (fe < fr) { simplex[n] = xe; fv[n] = fe; }
                else { simplex[n] = xr; fv[n] = fr; }
            }
            else if (fr < fv[n - 1])
            {
                simplex[n] = xr; fv[n] = fr;
            }
            else
            {
                // Сжатие
                double[] xc = new double[n];
                if (fr < fv[n])
                    for (int i = 0; i < n; i++) xc[i] = centroid[i] + rho * (xr[i] - centroid[i]);
                else
                    for (int i = 0; i < n; i++) xc[i] = centroid[i] + rho * (simplex[n][i] - centroid[i]);
                double fc = f(xc);
                if (fc < Math.Min(fr, fv[n])) { simplex[n] = xc; fv[n] = fc; }
                else
                {
                    // Сжатие всего симплекса к лучшей вершине
                    for (int j = 1; j < m; j++)
                    {
                        for (int i = 0; i < n; i++)
                            simplex[j][i] = simplex[0][i] + sigma * (simplex[j][i] - simplex[0][i]);
                        fv[j] = f(simplex[j]);
                    }
                }
            }
        }

        // Финальная сортировка
        int[] o = new int[m];
        for (int i = 0; i < m; i++) o[i] = i;
        Array.Sort(o, (a, b) => fv[a].CompareTo(fv[b]));
        fBest = fv[o[0]];
        iterationsUsed = iter;
        return simplex[o[0]];
    }
}
