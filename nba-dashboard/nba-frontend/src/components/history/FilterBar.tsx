import { Picker } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import SeasonRange from "@/components/paper/SeasonRange"
import { TEAM_INFO } from "@/data/teams"
import { FIRST_SEASON, seasonOf, seasonYears } from "@/lib/season"
import type { HistoryFilter } from "@/types/history"

interface FilterBarProps {
  filter: HistoryFilter
  onFilterChange: (filter: HistoryFilter) => void
  onReset: () => void
}

const TEAMS = [
  { value: 0, label: "All teams" },
  ...Object.entries(TEAM_INFO)
    .map(([id, info]) => ({ value: Number(id), label: info.fullName }))
    .sort((a, b) => a.label.localeCompare(b.label)),
]

export default function FilterBar({ filter, onFilterChange, onReset }: FilterBarProps) {
  return (
    <div className="filters">
      <div className="filter lead-filter">
        <span className="kicker quiet" aria-hidden="true">Team</span>
        <Picker label="Team" value={filter.teamId ?? 0} options={TEAMS} onChange={teamId => onFilterChange({ ...filter, teamId: teamId || null })} />
      </div>
      <SeasonRange years={seasonYears(FIRST_SEASON, seasonOf())} from={filter.fromSeason} to={filter.toSeason} onChange={(fromSeason, toSeason) => onFilterChange({ ...filter, fromSeason, toSeason })} />
      <button type="button" className="link" onClick={onReset}><Icon name="retry" />Reset</button>
    </div>
  )
}
