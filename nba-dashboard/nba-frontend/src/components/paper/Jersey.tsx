import dark from "../../assets/portraits/jersey-dark.webp"
import light from "../../assets/portraits/jersey-light.webp"
import { jerseyLetters, jerseyName } from "../../lib/jersey"

type Props = {
  name: string
  /** As the database has it. Left off the jersey when blank. */
  number: string | null
  /** The panel behind the jersey. */
  ground: string
  /** The light jersey reads best on dark panels, the dark one on light panels. */
  shade: "dark" | "light"
}

/** Stands in for a player without a cleared photo: a blank printed jersey with the name and number set in type. */
export default function Jersey({ name, number, ground, shade }: Props) {
  const back = jerseyName(name)
  const digits = number?.trim()
  // The team color sits slightly off register behind the type, as it does in the printed portraits.
  const type = (fill: string, x: number, y: number) => (
    <g fill={fill} stroke={fill} textAnchor="middle" transform={`translate(${x} ${y})`}>
      <text x="450" y="440" fontSize={jerseyLetters(back)} strokeWidth="1.5" letterSpacing="3">{back}</text>
      {digits && <text x="450" y="668" fontSize="244" strokeWidth="8">{digits}</text>}
    </g>
  )
  return (
    <svg className="jersey" viewBox="0 0 900 900" aria-hidden="true">
      <image href={shade === "dark" ? dark : light} width="900" height="900" />
      {type(ground, -6, 5)}
      {type(shade === "dark" ? "#faf7ef" : "#201e19", 0, 0)}
    </svg>
  )
}
