import { Space, Typography } from "antd";
import type { ReactNode } from "react";

/* 后台页头统一结构：图标 + 标题 + 右侧操作。
   页头只放"这是哪个页面"，不放解释性副标题 —— 说明性内容写进代码注释。 */
export function AdminPageHeader({
  icon,
  title,
  extra,
}: {
  icon: ReactNode;
  title: string;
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
      </div>
      {extra}
    </div>
  );
}
