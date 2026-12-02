import {
  AppstoreOutlined,
  LayoutOutlined,
  ReloadOutlined,
  SearchOutlined,
} from "@ant-design/icons";
import {
  Alert,
  Button,
  Card,
  Descriptions,
  Drawer,
  Empty,
  Flex,
  Segmented,
  Select,
  Space,
  Spin,
  Table,
  Tag,
  Typography,
} from "antd";
import type { ColumnsType } from "antd/es/table";
import { useList } from "@refinedev/core";
import dayjs from "dayjs";
import { useState } from "react";
import { AdminApiError, getPageConfigPage, isPermissionDenied } from "../api/client";
import type {
  AdminPageConfigBlock,
  AdminPageConfigDetail,
  AdminPageConfigNavItem,
  AdminPageConfigSummary,
  AdminPrincipal,
} from "../api/types";

type AreaFilter = "all" | "public" | "account";

export function areaLabel(area: string): string {
  return area === "public" ? "公开区" : area === "account" ? "账户区" : area;
}

function areaColor(area: string): string {
  return area === "public" ? "geekblue" : "purple";
}

export function pageStatusLabel(status: string): string {
  if (status === "published") return "已发布";
  if (status === "draft") return "草稿";
  if (status === "offline") return "已下线";
  return status;
}

function pageStatusColor(status: string): string {
  if (status === "published") return "green";
  if (status === "draft") return "gold";
  return "default";
}

export function pageTypeLabel(pageType: string): string {
  const labels: Record<string, string> = {
    standard: "普通展示",
    data: "数据驱动",
    app: "重型应用",
  };
  return labels[pageType] ?? pageType;
}

export function accessPolicyLabel(accessPolicy: string): string {
  const labels: Record<string, string> = {
    public: "公开访问",
    authenticated: "需要登录",
  };
  return labels[accessPolicy] ?? accessPolicy;
}

export function registrationStatusLabel(status: string): string {
  const labels: Record<string, string> = {
    unverified: "未核实",
    registered: "已注册",
    missing: "代码缺失",
  };
  return labels[status] ?? status;
}

function registrationStatusColor(status: string): string {
  if (status === "registered") return "green";
  if (status === "missing") return "red";
  return "gold";
}

export function templateLabel(template: string): string {
  const labels: Record<string, string> = {
    marketing_home: "营销首页",
    product: "产品页",
    help: "帮助中心",
    account: "账户页",
  };
  return labels[template] ?? template;
}

export function blockTypeLabel(blockType: string): string {
  const labels: Record<string, string> = {
    nav: "导航",
    hero: "首屏",
    cards: "卡片",
    list: "列表",
    cta: "行动入口",
    text: "文案",
    form: "表单",
    data_list: "数据列表",
  };
  return labels[blockType] ?? blockType;
}

function friendlyError(error: unknown, fallback: string): string {
  if (isPermissionDenied(error)) {
    return "当前账号没有 product.read 权限，不能查看页面库。";
  }
  if (error instanceof AdminApiError) {
    return `${fallback}：${error.message}${error.correlationId ? `（${error.correlationId}）` : ""}`;
  }
  return error instanceof Error ? `${fallback}：${error.message}` : fallback;
}

export function PageConfigPage({ session }: { session: AdminPrincipal }) {
  const canRead = session.permissions.includes("product.read");
  const [areaFilter, setAreaFilter] = useState<AreaFilter>("all");
  const [statusFilter, setStatusFilter] = useState<string>("all");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<AdminPageConfigDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);

  const filters: Array<{ field: string; operator: "eq"; value: string }> = [];
  if (areaFilter !== "all") filters.push({ field: "area", operator: "eq", value: areaFilter });
  if (statusFilter !== "all") {
    filters.push({ field: "status", operator: "eq", value: statusFilter });
  }

  const { result, query } = useList<AdminPageConfigSummary>({
    resource: "page-config",
    filters,
    pagination: { mode: "off" },
    // 与订单/订阅/审计同一原则：没有读权限就不发请求，避免用空表掩盖授权问题。
    queryOptions: { refetchOnWindowFocus: false, enabled: canRead },
  });

  const pages = result.data;
  const isLoading = query.isLoading;
  const isError = query.isError;
  const error = query.error;
  const refetch = query.refetch;
  const isFetching = query.isFetching;

  const publicCount = pages.filter((page) => page.area === "public").length;
  const accountCount = pages.filter((page) => page.area === "account").length;

  async function openPage(id: string) {
    setSelectedId(id);
    setDetail(null);
    setDetailError(null);
    setDetailLoading(true);
    try {
      setDetail(await getPageConfigPage(id));
    } catch (loadError) {
      setDetailError(friendlyError(loadError, "页面详情加载失败"));
    } finally {
      setDetailLoading(false);
    }
  }

  function closeDrawer() {
    setSelectedId(null);
    setDetail(null);
    setDetailError(null);
  }

  const columns: ColumnsType<AdminPageConfigSummary> = [
    {
      title: "页面",
      dataIndex: "name",
      width: 240,
      render: (_, page) => (
        <div>
          <Typography.Text strong>{page.name}</Typography.Text>
          <div className="page-config-mono">{page.pageKey ?? "未分配 pageKey"}</div>
          <div className="page-config-route">{page.route}</div>
        </div>
      ),
    },
    {
      title: "区域",
      dataIndex: "area",
      width: 100,
      render: (area: string) => <Tag color={areaColor(area)}>{areaLabel(area)}</Tag>,
    },
    {
      title: "页面类型",
      dataIndex: "pageType",
      width: 110,
      render: (pageType: string) => pageTypeLabel(pageType),
    },
    {
      title: "运营启用",
      dataIndex: "enabled",
      width: 100,
      render: (enabled: boolean) => (
        <Tag color={enabled ? "green" : "default"}>{enabled ? "启用" : "停用"}</Tag>
      ),
    },
    {
      title: "注册核实",
      dataIndex: "registrationStatus",
      width: 110,
      render: (status: string) => (
        <Tag color={registrationStatusColor(status)}>{registrationStatusLabel(status)}</Tag>
      ),
    },
    {
      title: "访问策略",
      dataIndex: "accessPolicy",
      width: 110,
      render: (accessPolicy: string) => accessPolicyLabel(accessPolicy),
    },
    {
      title: "导航位置",
      key: "navItems",
      width: 120,
      render: (_, page) => (
        <div>
          <strong>{page.navItems.length}</strong> 个位置
          <div>
            <Typography.Text type="secondary">
              {page.navItems.filter((item) => item.visible).length} 个显示
            </Typography.Text>
          </div>
        </div>
      ),
    },
    {
      title: "更新时间",
      dataIndex: "updatedAt",
      width: 160,
      render: (value: string) => (
        <span className="date-cell">{dayjs(value).format("YYYY-MM-DD HH:mm")}</span>
      ),
    },
    {
      title: "",
      key: "actions",
      width: 80,
      fixed: "right",
      render: (_, page) => (
        <Button type="link" size="small" onClick={() => void openPage(page.id)}>
          查看
        </Button>
      ),
    },
  ];

  const navColumns: ColumnsType<AdminPageConfigNavItem> = [
    { title: "导航位置", dataIndex: "navKey", width: 170 },
    { title: "分组", dataIndex: "groupKey", width: 100 },
    { title: "导航名称", dataIndex: "label" },
    { title: "排序", dataIndex: "sortOrder", width: 70 },
    {
      title: "显示",
      dataIndex: "visible",
      width: 80,
      render: (visible: boolean) => (
        <Tag color={visible ? "green" : "default"}>{visible ? "显示" : "隐藏"}</Tag>
      ),
    },
  ];

  const blockColumns: ColumnsType<AdminPageConfigBlock> = [
    { title: "顺序", dataIndex: "sortOrder", width: 70 },
    {
      title: "区块",
      dataIndex: "label",
      render: (_, block) => (
        <div>
          <Typography.Text>{block.label}</Typography.Text>
          <div className="page-config-mono">{block.blockKey}</div>
        </div>
      ),
    },
    {
      title: "类型",
      dataIndex: "blockType",
      width: 110,
      render: (value: string) => blockTypeLabel(value),
    },
    {
      title: "开关",
      dataIndex: "enabled",
      width: 80,
      render: (enabled: boolean) => (
        <Tag color={enabled ? "green" : "default"}>{enabled ? "启用" : "关闭"}</Tag>
      ),
    },
    {
      title: "数据绑定",
      dataIndex: "dataBound",
      width: 100,
      render: (dataBound: boolean) =>
        dataBound ? <Tag color="cyan">真实数据</Tag> : "静态",
    },
  ];

  return (
    <div className="page-container">
      <div className="page-heading">
        <div>
          <Space size={10} align="center">
            <LayoutOutlined className="page-icon" />
            <Typography.Title level={2} className="page-title">
              页面与导航
            </Typography.Title>
          </Space>
          <Typography.Paragraph className="page-subtitle">
            页面代码与路由由 Next.js 注册；这里只读核对页面身份、访问策略和导航位置。
          </Typography.Paragraph>
        </div>
        {canRead ? (
          <Space size={8} wrap>
            <Tag color="blue">只读 · 注册与导航阶段 1</Tag>
            <Tag>公开区 {publicCount} 页</Tag>
            <Tag>账户区 {accountCount} 页</Tag>
          </Space>
        ) : (
          <Tag>无读取权限</Tag>
        )}
      </div>

      {!canRead ? (
        <Alert
          type="warning"
          showIcon
          className="page-alert"
          message="当前账号没有 product.read 权限"
          description="页面库沿用现有产品只读权限；第一阶段不新增 page.read，避免给存量管理员补授权。"
        />
      ) : (
        <>
          <Alert
            type="info"
            showIcon
            className="page-alert"
            message="本阶段只读，所有旧页面均为未核实"
            description="数据库记录不会自动创建 Next.js 路由。registrationStatus 只能由后续代码注册清单同步，Admin 不提供修改入口，也不提供页面编辑、区块开关或发布。"
          />

          {isError ? (
            <Alert
              type="error"
              showIcon
              className="page-alert"
              message="页面库加载失败"
              description={friendlyError(error, "请检查 Admin 服务是否在线")}
              action={
                <Button size="small" onClick={() => void refetch()}>
                  重试
                </Button>
              }
            />
          ) : null}

          <Card className="orders-card page-config-filter-card" variant="borderless">
            <Flex className="orders-toolbar" justify="space-between" gap={12} wrap>
              <Space size={10} wrap>
                <Segmented
                  value={areaFilter}
                  options={[
                    { label: "全部页面", value: "all" },
                    { label: "公开区", value: "public" },
                    { label: "账户区", value: "account" },
                  ]}
                  onChange={(value) => setAreaFilter(value as AreaFilter)}
                />
                <Select
                  value={statusFilter}
                  style={{ width: 132 }}
                  options={[
                    { label: "全部遗留状态", value: "all" },
                    { label: "已发布（遗留）", value: "published" },
                    { label: "草稿（遗留）", value: "draft" },
                  ]}
                  onChange={setStatusFilter}
                />
                <Button
                  icon={<ReloadOutlined />}
                  onClick={() => void refetch()}
                  loading={isFetching}
                >
                  刷新
                </Button>
              </Space>
              <Space size={6} className="orders-meta">
                <SearchOutlined />
                <span>服务端按区域和遗留状态过滤，最多返回 100 页</span>
              </Space>
            </Flex>
          </Card>

          <Card className="orders-card page-config-table-card" variant="borderless">
            <Table<AdminPageConfigSummary>
              rowKey="id"
              columns={columns}
              dataSource={pages}
              loading={isLoading}
              pagination={false}
              scroll={{ x: 1280 }}
              locale={{
                emptyText: (
                  <Empty
                    image={Empty.PRESENTED_IMAGE_SIMPLE}
                    description={
                      areaFilter === "all" && statusFilter === "all"
                        ? "页面库还没有数据，请先执行 seed"
                        : "当前筛选没有页面"
                    }
                  />
                ),
              }}
              className="orders-table"
            />
          </Card>

          <div className="drawer-security subscriptions-note">
            <AppstoreOutlined />
            <span>
              隐藏导航不影响直接 URL；运营启用不替代身份鉴权；账户区页面固定 noindex。
            </span>
          </div>
        </>
      )}

      <Drawer
        title={detail ? `${detail.name} · 页面详情` : "页面详情"}
        open={selectedId !== null}
        onClose={closeDrawer}
        width={760}
        destroyOnHidden
      >
        {detailLoading ? (
          <div className="page-config-drawer-loading">
            <Spin />
          </div>
        ) : detailError ? (
          <Alert
            type="error"
            showIcon
            message="页面详情加载失败"
            description={detailError}
            action={
              selectedId ? (
                <Button size="small" onClick={() => void openPage(selectedId)}>
                  重试
                </Button>
              ) : null
            }
          />
        ) : detail ? (
          <Space direction="vertical" size={18} className="drawer-body">
            <Space size={8} wrap>
              <Tag color={areaColor(detail.area)}>{areaLabel(detail.area)}</Tag>
              <Tag>{pageTypeLabel(detail.pageType)}</Tag>
              <Tag color={detail.enabled ? "green" : "default"}>
                {detail.enabled ? "运营启用" : "运营停用"}
              </Tag>
              <Tag color={registrationStatusColor(detail.registrationStatus)}>
                {registrationStatusLabel(detail.registrationStatus)}
              </Tag>
              <Tag>{accessPolicyLabel(detail.accessPolicy)}</Tag>
            </Space>

            <Typography.Paragraph type="secondary" style={{ margin: 0 }}>
              {detail.description || "暂无页面说明。"}
            </Typography.Paragraph>

            <Descriptions
              column={2}
              size="small"
              items={[
                {
                  key: "pageKey",
                  label: "业务 pageKey",
                  children: (
                    <span className="page-config-mono">{detail.pageKey ?? "未分配"}</span>
                  ),
                },
                {
                  key: "route",
                  label: "代码路由",
                  children: <span className="page-config-mono">{detail.route}</span>,
                },
                {
                  key: "template",
                  label: "代码模板",
                  children: templateLabel(detail.template),
                },
                {
                  key: "accessPolicy",
                  label: "访问策略",
                  children: accessPolicyLabel(detail.accessPolicy),
                },
                {
                  key: "registrySyncedAt",
                  label: "清单同步时间",
                  children: detail.registrySyncedAt
                    ? dayjs(detail.registrySyncedAt).format("YYYY-MM-DD HH:mm")
                    : "尚未同步",
                },
                {
                  key: "updatedAt",
                  label: "更新时间",
                  children: dayjs(detail.updatedAt).format("YYYY-MM-DD HH:mm"),
                },
                {
                  key: "seo",
                  label: "SEO",
                  span: 2,
                  children:
                    detail.area === "account"
                      ? "账户页固定 noindex，不提供标题和描述字段。"
                      : `${detail.seoTitle || "未填写标题"}${detail.seoDescription ? ` · ${detail.seoDescription}` : ""}`,
                },
              ]}
            />

            <div>
              <Typography.Title level={5} className="page-config-drawer-title">
                导航位置（只读）
              </Typography.Title>
              <Table<AdminPageConfigNavItem>
                rowKey="id"
                size="small"
                columns={navColumns}
                dataSource={detail.navItems}
                pagination={false}
                scroll={{ x: 620 }}
              />
            </div>

            <div>
              <Typography.Title level={5} className="page-config-drawer-title">
                第一阶段遗留字段
              </Typography.Title>
              <Descriptions
                column={2}
                size="small"
                items={[
                  {
                    key: "legacyStatus",
                    label: "旧发布状态",
                    children: (
                      <Tag color={pageStatusColor(detail.status)}>
                        {pageStatusLabel(detail.status)}
                      </Tag>
                    ),
                  },
                  {
                    key: "legacyPublishedAt",
                    label: "旧发布时间",
                    children: detail.publishedAt
                      ? dayjs(detail.publishedAt).format("YYYY-MM-DD HH:mm")
                      : "—",
                  },
                  {
                    key: "legacyNavKey",
                    label: "旧导航字段",
                    children: detail.navKey || "—",
                  },
                  {
                    key: "legacySortOrder",
                    label: "旧排序字段",
                    children: detail.sortOrder,
                  },
                ]}
              />
            </div>

            <div>
              <Typography.Title level={5} className="page-config-drawer-title">
                历史信息 · 页面区块
              </Typography.Title>
              <Table<AdminPageConfigBlock>
                rowKey="id"
                size="small"
                columns={blockColumns}
                dataSource={detail.blocks}
                pagination={false}
                scroll={{ x: 640 }}
              />
            </div>

            <div>
              <Typography.Title level={5} className="page-config-drawer-title">
                历史信息 · 最近发布
              </Typography.Title>
              {detail.latestRelease ? (
                <Descriptions
                  column={2}
                  size="small"
                  items={[
                    {
                      key: "version",
                      label: "版本",
                      children: detail.latestRelease.version,
                    },
                    {
                      key: "publishedAt",
                      label: "发布时间",
                      children: dayjs(detail.latestRelease.publishedAt).format(
                        "YYYY-MM-DD HH:mm",
                      ),
                    },
                    {
                      key: "status",
                      label: "状态",
                      children: pageStatusLabel(detail.latestRelease.status),
                    },
                    {
                      key: "note",
                      label: "备注",
                      children: detail.latestRelease.note || "—",
                    },
                  ]}
                />
              ) : (
                <Empty
                  image={Empty.PRESENTED_IMAGE_SIMPLE}
                  description={
                    detail.status === "published"
                      ? "页面状态已是已发布，但还没有写入发布快照。"
                      : "还没有发布记录；当前看到的是草稿数据。"
                  }
                />
              )}
            </div>

            <Alert
              type="info"
              showIcon
              message="只读详情"
              description="本阶段只核对页面身份、注册状态与导航关系；不提供编辑、区块开关、保存草稿或发布。"
            />
          </Space>
        ) : null}
      </Drawer>
    </div>
  );
}
