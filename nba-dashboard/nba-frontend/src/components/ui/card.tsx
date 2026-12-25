import type { HTMLAttributes } from "react"

type Props = HTMLAttributes<HTMLElement>

export const Card = ({ className = "", ...props }: Props) =>
  <div className={`min-w-0 border-t-2 border-foreground pt-4 ${className}`} {...props} />

export const CardHeader = ({ className = "", ...props }: Props) =>
  <div className={`flex flex-col space-y-1.5 pb-3 ${className}`} {...props} />

export const CardTitle = ({ className = "", ...props }: Props) =>
  <h3 className={`font-[family-name:var(--serif)] text-[25px] font-extrabold leading-[1.04] tracking-[-0.03em] ${className}`} {...props} />

export const CardContent = (props: Props) => <div {...props} />
