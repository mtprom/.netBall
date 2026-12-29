import type { Portrait } from "../../data/portraits"

/** The credit each photo's license asks for. It goes wherever the portrait does. */
export default function PhotoCredit({ portrait }: { portrait: Portrait }) {
  const { author, year, licence, licenceUrl, sourceUrl } = portrait
  return (
    <p className="art-credit">
      <a href={sourceUrl} target="_blank" rel="noreferrer">Photo{year && ` (${year})`}: {author}</a>,{" "}
      {licenceUrl ? <a href={licenceUrl} target="_blank" rel="noreferrer">{licence}</a> : licence}. Cut out and printed as newsprint.
    </p>
  )
}
