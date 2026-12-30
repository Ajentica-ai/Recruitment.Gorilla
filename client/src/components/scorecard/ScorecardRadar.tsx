import { PolarAngleAxis, PolarGrid, PolarRadiusAxis, Radar, RadarChart, ResponsiveContainer } from 'recharts';

import { useTheme } from '../../theme/ThemeContext';
import type { ScorecardDomain } from '../../types';
import { accentFor, chartChrome } from '../../utils/chartColors';
import { twoLines } from '../../utils/twoLines';

const clip = (line: string) => (line.length > 22 ? `${line.slice(0, 21)}…` : line);

/**
 * The domain averages as a shape, with the hiring bar as a dashed ring. Decoration for sighted readers: the domain list
 * below carries every number, so this is hidden from screen readers and left out on narrow screens.
 */
export default function ScorecardRadar({ domains, hiringBar }: { domains: ScorecardDomain[]; hiringBar: number }) {
  const { theme } = useTheme();
  const chrome = chartChrome(theme);
  const accent = accentFor(theme);
  const data = domains
    .filter((d) => d.average != null)
    .map((d) => ({ name: d.name, average: d.average!, bar: hiringBar }));

  return (
    <div aria-hidden="true" className="h-80 w-full" data-testid="scorecard-radar">
      <ResponsiveContainer width="100%" height="100%">
        <RadarChart data={data} outerRadius="62%">
          <PolarGrid stroke={chrome.grid} />
          <PolarAngleAxis
            dataKey="name"
            tick={({ x, y, textAnchor, payload, index }) => {
              const lines = twoLines(payload.value as string).map(clip);
              const px = Number(x);
              return (
                <text x={px} y={Number(y) - 8} textAnchor={textAnchor} fontSize={11} fill={chrome.axis}>
                  {lines.map((line, i) => (
                    <tspan key={i} x={px} dy={i === 0 ? 0 : 12}>{line}</tspan>
                  ))}
                  <tspan x={px} dy={13} fontWeight={700} fill={chrome.tooltipText}>{data[index]?.average.toFixed(1)}</tspan>
                </text>
              );
            }}
          />
          {/* Fixed to the rating scale. Without a domain recharts fits the axis to the data and the ring stops meaning 3.0. */}
          <PolarRadiusAxis domain={[0, 5]} tickCount={6} tick={false} axisLine={false} />
          {/* The bar first, so the candidate's shape is drawn over it. */}
          <Radar dataKey="bar" stroke={chrome.axis} strokeDasharray="4 3" fill="none" isAnimationActive={false} />
          <Radar dataKey="average" stroke={accent} strokeWidth={2} fill={accent} fillOpacity={0.18} dot={{ r: 3, fill: accent, fillOpacity: 1 }} isAnimationActive={false} />
        </RadarChart>
      </ResponsiveContainer>
    </div>
  );
}
