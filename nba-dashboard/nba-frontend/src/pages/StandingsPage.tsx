import { seasonLabel, seasonOf } from "@/lib/season"
import { PageHead } from "@/components/paper/controls"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useState, useEffect, useMemo } from "react"
import StandingsTable from "@/components/standings/StandingsTable"
import { Tabs, TabsList, TabsTrigger, TabsContent } from "@/components/ui/tabs"
import { Skeleton } from "@/components/ui/skeleton"
import { getStandings } from "@/api/standings"
import type { StandingsEntry } from "@/types"

export default function StandingsPage() {
  usePageTitle("Standings")
  const [standings, setStandings] = useState<StandingsEntry[]>([])
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    async function load() {
      try {
        const data = await getStandings()
        setStandings(data)
      } catch (err) {
        console.error("Failed to load standings", err)
      } finally {
        setLoading(false)
      }
    }
    load()
  }, [])

  const eastern = useMemo(
    () =>
      standings
        .filter((s) => s.conference.toLowerCase().startsWith("east"))
        .sort((a, b) => a.confRank - b.confRank),
    [standings]
  )

  const western = useMemo(
    () =>
      standings
        .filter((s) => s.conference.toLowerCase().startsWith("west"))
        .sort((a, b) => a.confRank - b.confRank),
    [standings]
  )

  return (
    <div>
        <PageHead kicker="The race" title="Standings" note={<>{seasonLabel(seasonOf())} regular season</>} />

        {loading ? (
          <div className="space-y-3">
            {Array.from({ length: 15 }).map((_, i) => (
              <Skeleton key={i} className="h-12 w-full" />
            ))}
          </div>
        ) : (
          <Tabs defaultValue="east">
            <TabsList className="mb-4">
              <TabsTrigger value="east">Eastern Conference</TabsTrigger>
              <TabsTrigger value="west">Western Conference</TabsTrigger>
            </TabsList>

            <TabsContent value="east">
              <StandingsTable standings={eastern} />
            </TabsContent>

            <TabsContent value="west">
              <StandingsTable standings={western} />
            </TabsContent>
          </Tabs>
        )}
    </div>
  )
}
