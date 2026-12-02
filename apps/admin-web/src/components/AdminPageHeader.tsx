import { Space, Typography } from "antd";
import type { ReactNode } from "react";

/* 后台页头统一结构：图标 + 标题 + 一句说明 + 右侧操作。 */
export function AdminPageHeader({
  icon,
  title,
  subtitle,
  extra,
}: {
  icon: ReactNode;
  title: string;
  subtitle: string;
  extra?: ReactNode;
}) {
  return (
    <div className="page-heading">
      <div>
        <Space size={10} align="center">
          <span className="page-icon">{icon}</span>
          <Typography.Title level={2} className="page-title">
            {title}
          </Typography.Title>
        </Space>
        <Typography.Paragraph className="page-subtitle">{subtitle}</Typography.Paragraph>
      </div>
      {extra}
    </div>
  );
}
