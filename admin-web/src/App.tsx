import "dayjs/locale/zh-cn";
import { ConfigProvider, App as AntApp, Spin, Result, Button, Typography } from "antd";
import type { ThemeConfig } from "antd";
import zhCN from "antd/locale/zh_CN";
import { Refine } from "@refinedev/core";
import { lazy, Suspense, useEffect, useState } from "react";
import { BrowserRouter, Navigate, Outlet, Route, Routes } from "react-router-dom";
import { bootstrapSession, logout as apiLogout } from "./api/client";
import type { AdminPrincipal } from "./api/types";
import { AdminShell } from "./components/AdminShell";
import { dataProvider } from "./providers/data-provider";
import { designTokens } from "./generated/design-tokens";
import "./styles.css";

// 页面按需加载：登录后只拉当前业务页，避免首屏把 9 个页面一起下载。
// 这里只改导入方式，页面组件本身和路由行为保持不变。
const LoginPage = lazy(() =>
  import("./pages/LoginPage").then((m) => ({ default: m.LoginPage })),
);
const MarketPage = lazy(() =>
  import("./pages/MarketPage").then((m) => ({ default: m.MarketPage })),
);
const ModuleReleasesPage = lazy(() =>
  import("./pages/ModuleReleasesPage").then((m) => ({ default: m.ModuleReleasesPage })),
);
const PlansPage = lazy(() =>
  import("./pages/PlansPage").then((m) => ({ default: m.PlansPage })),
);
const CreditsPage = lazy(() =>
  import("./pages/CreditsPage").then((m) => ({ default: m.CreditsPage })),
);
const OrdersPage = lazy(() =>
  import("./pages/OrdersPage").then((m) => ({ default: m.OrdersPage })),
);
const SubscriptionsPage = lazy(() =>
  import("./pages/SubscriptionsPage").then((m) => ({ default: m.SubscriptionsPage })),
);
const AuditPage = lazy(() =>
  import("./pages/AuditPage").then((m) => ({ default: m.AuditPage })),
);
const PageConfigPage = lazy(() =>
  import("./pages/PageConfigPage").then((m) => ({ default: m.PageConfigPage })),
);
const UsersPage = lazy(() =>
  import("./pages/UsersPage").then((m) => ({ default: m.UsersPage })),
);
const PackageReleasesPage = lazy(() =>
  import("./pages/PackageReleasesPage").then((m) => ({
    default: m.PackageReleasesPage,
  })),
);
const SettingsPage = lazy(() =>
  import("./pages/SettingsPage").then((m) => ({ default: m.SettingsPage })),
);

const theme: ThemeConfig = {
  token: {
    colorPrimary: designTokens.admin.colorPrimary,
    colorPrimaryActive: designTokens.admin.colorPrimaryActive,
    colorInfo: designTokens.admin.colorInfo,
    colorSuccess: designTokens.admin.colorSuccess,
    colorWarning: "#b45f06",
    borderRadius: 10,
    fontFamily:
      '"Inter", "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", sans-serif',
  },
  components: {
    Layout: {
      headerBg: "#ffffff",
      siderBg: designTokens.admin.shellBg,
    },
    Menu: {
      darkItemBg: "transparent",
      darkItemSelectedBg: "#0e3a2a",
      darkItemSelectedColor: "#d7fff2",
    },
    Table: {
      headerBg: "#f5f8f7",
    },
  },
};

function LoginLoading() {
  return (
    <div className="boot-screen">
      <Spin size="large" />
      <Typography.Text type="secondary">正在加载登录页…</Typography.Text>
    </div>
  );
}

function ContentLoading() {
  return (
    <div
      style={{
        minHeight: "50vh",
        display: "flex",
        flexDirection: "column",
        alignItems: "center",
        justifyContent: "center",
        gap: 14,
      }}
    >
      <Spin size="large" />
      <Typography.Text type="secondary">正在加载后台页面…</Typography.Text>
    </div>
  );
}

function ProtectedShell({
  session,
  onLogout,
}: {
  session: AdminPrincipal;
  onLogout: () => void;
}) {
  return (
    <AdminShell session={session} onLogout={onLogout}>
      <Suspense fallback={<ContentLoading />}>
        <Outlet />
      </Suspense>
    </AdminShell>
  );
}

function App() {
  const [session, setSession] = useState<AdminPrincipal | null>(null);
  const [bootstrapping, setBootstrapping] = useState(true);
  const [bootstrapError, setBootstrapError] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    bootstrapSession()
      .then((principal) => {
        if (alive) setSession(principal);
      })
      .catch((error: unknown) => {
        if (alive) {
          setBootstrapError(
            error instanceof Error ? error.message : "会话初始化失败，请刷新重试",
          );
        }
      })
      .finally(() => {
        if (alive) setBootstrapping(false);
      });
    return () => {
      alive = false;
    };
  }, []);

  async function handleLogout() {
    try {
      await apiLogout();
    } finally {
      setSession(null);
    }
  }

  if (bootstrapping) {
    return (
      <div className="boot-screen">
        <Spin size="large" />
        <Typography.Text type="secondary">正在恢复管理员会话…</Typography.Text>
      </div>
    );
  }

  if (bootstrapError) {
    return (
      <div className="boot-screen">
        <Result
          status="warning"
          title="后台会话初始化失败"
          subTitle={bootstrapError}
          extra={
            <Button type="primary" onClick={() => window.location.reload()}>
              重新加载
            </Button>
          }
        />
      </div>
    );
  }

  return (
    <ConfigProvider locale={zhCN} theme={theme}>
      <AntApp>
        <Refine
          dataProvider={dataProvider}
          options={{ disableTelemetry: true, syncWithLocation: false }}
        >
          <BrowserRouter basename="/admin-next">
            <Routes>
              <Route
                path="/login"
                element={
                  session ? (
                    <Navigate to="/orders" replace />
                  ) : (
                    <Suspense fallback={<LoginLoading />}>
                      <LoginPage onLogin={setSession} />
                    </Suspense>
                  )
                }
              />
              <Route
                element={
                  session ? (
                    <ProtectedShell session={session} onLogout={handleLogout} />
                  ) : (
                    <Navigate to="/login" replace />
                  )
                }
              >
                <Route path="/orders" element={<OrdersPage session={session!} />} />
                <Route
                  path="/subscriptions"
                  element={<SubscriptionsPage session={session!} />}
                />
                <Route path="/audit" element={<AuditPage session={session!} />} />
                <Route path="/users" element={<UsersPage session={session!} />} />
                <Route path="/market" element={<MarketPage session={session!} />} />
                <Route
                  path="/module-releases"
                  element={<ModuleReleasesPage session={session!} />}
                />
                <Route
                  path="/package-releases"
                  element={<PackageReleasesPage session={session!} />}
                />
                <Route path="/plans" element={<PlansPage session={session!} />} />
                <Route path="/credits" element={<CreditsPage session={session!} />} />
                <Route
                  path="/page-config"
                  element={<PageConfigPage session={session!} />}
                />
                <Route path="/settings" element={<SettingsPage session={session!} />} />
              </Route>
              <Route
                path="*"
                element={<Navigate to={session ? "/orders" : "/login"} replace />}
              />
            </Routes>
          </BrowserRouter>
        </Refine>
      </AntApp>
    </ConfigProvider>
  );
}

export default App;
