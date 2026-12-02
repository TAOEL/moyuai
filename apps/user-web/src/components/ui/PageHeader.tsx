import type { ReactNode } from "react";
/* 页面标题区：统一眉标 + 标题 + 说明 + 右侧动作，避免每页自己拼字号。 */
export function PageHeader({
  eyebrow,
  title,
  description,
  actions,
}: {
  eyebrow?: string;
  title: string;
  description?: string;
  actions?: ReactNode;
}) {
  return (
    <div className="row between gap-24" style={{ alignItems: "flex-end", flexWrap: "wrap" }}>
      <div className="stack gap-8">
        {eyebrow ? <p className="eyebrow">{eyebrow}</p> : null}
        <h1 className="h2">{title}</h1>
        {description ? <p className="lead" style={{ maxWidth: 720 }}>{description}</p> : null}
      </div>
      {actions ? <div className="row gap-8">{actions}</div> : null}
    </div>
  );
}

export function SectionHead({
  eyebrow,
  title,
  description,
  actions,
}: {
  eyebrow?: string;
  title: string;
  description?: string;
  actions?: ReactNode;
}) {
  return (
    <div className="section-head">
      <div>
        {eyebrow ? <p className="eyebrow">{eyebrow}</p> : null}
        <h2 className="h2" style={{ fontSize: 24 }}>{title}</h2>
        {description ? <p>{description}</p> : null}
      </div>
      {actions}
    </div>
  );
}
