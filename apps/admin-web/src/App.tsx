import "dayjs/locale/zh-cn";
import { ConfigProvider, App as AntApp, Spin, Result, Button, Typography, theme as antdTheme } from "antd";
import type { ThemeConfig } from "antd";
import zhCN from "antd/locale/zh_CN";
import { Refine } from "@refinedev/core";
import { lazy, Suspense, useEffect, useState } from "react";
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation } from "react-router-dom";
import { bootstrapSession, logout as apiLogout } from "./api/client";
import type { AdminPrincipal } from "./api/types";
import { AdminShell } from "./components/AdminShell";
import { dataProvider } from "./providers/data-provider";
import { webTokens } from "./generated/design-tokens";
import type { WebThemeName } from "./generated/design-tokens";
import "./styles.css";

/** 统一登录所在的用户端地址：本地是 3001，部署时用 VITE_USER_WEB_ORIGIN 覆盖。 */
const USER_WEB_ORIGIN =
  (import.meta.env.VITE_USER_WEB_ORIGIN as string | undefined) ?? "http://127.0.0.1:3001";

// 页面按需加载：登录后只拉当前业务页，避免首屏把全部页面一起下载。
const LoginPage = lazy(() =>
  import("./pages/LoginPage").then((m) => ({ default: m.LoginPage })),
);
/** 统一登录回调：从 3001 带着一次性交接码跳回来，兑换成功后才有后台会话。 */
const SsoCallbackPage = lazy(() =>
  import("./pages/SsoCallbackPage").then((m) => ({ default: m.SsoCallbackPage })),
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
const OverviewPage = lazy(() =>
  import("./pages/OverviewPage").then((m) => ({ default: m.OverviewPage })),
);
const LicensesPage = lazy(() =>
  import("./pages/LicensesPage").then((m) => ({ default: m.LicensesPage })),
);
const DevicesPage = lazy(() =>
  import("./pages/DevicesPage").then((m) => ({ default: m.DevicesPage })),
);
const PrincipalsPage = lazy(() =>
  import("./pages/PrincipalsPage").then((m) => ({ default: m.PrincipalsPage })),
);
const KeyRotationsPage = lazy(() =>
  import("./pages/KeyRotationsPage").then((m) => ({ default: m.KeyRotationsPage })),
);
const AnnouncementsPage = lazy(() =>
  import("./pages/AnnouncementsPage").then((m) => ({ default: m.AnnouncementsPage })),
);
const FeedbackPage = lazy(() =>
  import("./pages/FeedbackPage").then((m) => ({ default: m.FeedbackPage })),
);

/*
 * 后台主题：默认深色，localStorage 记住选择。
 * 为什么不用两套 CSS：AntD 的颜色由算法生成，这里只把语义色喂给 token，
 * 组件内部层级（hover/disabled/边框）交给算法，避免出现"卡片是深色、输入框是白色"。
 */
function readThemeMode(): WebThemeName {
  try {
    return localStorage.getItem("moyu-admin-theme") === "light" ? "light" : "dark";
  } catch {
    return "dark";
  }
}

function buildTheme(mode: WebThemeName): ThemeConfig {
  const c = webTokens.themes[mode];
  return {
    /* cssVar：主题切换时只换 CSS 变量，已挂载的表格/下拉不会残留上一个主题的深色底。 */
    cssVar: { key: "moyu-admin" },
    algorithm: mode === "dark" ? antdTheme.darkAlgorithm : antdTheme.defaultAlgorithm,
    token: {
      /* 主色跟 v2 双主题走：Web/Admin 换主色不必改 CDR 的 v1 品牌层。 */
      colorPrimary: c.accent,
      colorPrimaryActive: webTokens.brand.accentActive,
      colorInfo: c.accent,
      colorSuccess: c.success,
      /* 橙底白字对比度只有约 3:1；主按钮文字与 user-web 一致用 accentInk（深棕黑）。 */
      colorTextLightSolid: c.accentInk,
      colorWarning: c.warning,
      colorError: c.danger,
      colorBgBase: c.bg,
      colorBgContainer: c.surface,
      colorBgElevated: c.elevated,
      colorText: c.text,
      colorTextSecondary: c.muted,
      colorBorder: c.line,
      colorBorderSecondary: c.line,
      borderRadius: 8,
      fontFamily:
        '"Inter", "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC", sans-serif',
    },
    components: {
      Layout: {
        headerBg: c.surface,
        siderBg: c.surface,
        bodyBg: c.bg,
      },
      Menu: {
        itemBg: "transparent",
        itemColor: c.muted,
        itemHoverBg: c.elevated,
        itemHoverColor: c.text,
        /* 选中底色跟主色走：rgba 由 --accent（品牌橙）换算；旧值 rgba(7,193,96,…) 是已废弃的微信绿。 */
        itemSelectedBg:
          mode === "dark" ? "rgba(255, 107, 53, 0.16)" : "rgba(255, 107, 53, 0.10)",
        itemSelectedColor: c.text,
        groupTitleColor: c.muted,
      },
      Table: {
        headerBg: c.elevated,
        headerColor: c.muted,
        rowHoverBg: c.elevated,
        borderColor: c.line,
      },
      Card: {
        colorBgContainer: c.surface,
        colorBorderSecondary: c.line,
      },
      Button: {
        defaultBg: c.surface,
        defaultBorderColor: c.line,
        defaultColor: c.text,
      },
    },
  };
}

function LoginLoading() {
  return (
    <div className="boot-screen">
      <Spin size="large" />
      <Typography.Text type="secondary">正在加载登录页…</Typography.Text>
    </div>
  );
}

/**
 * 未登录访问后台：整页跳到用户端统一登录（3001），并把当前后台路径作为 returnTo 带过去。
 * 为什么整页跳转而不是在后台内弹登录框：两个站点不同端口，只有前台才有用户 Cookie，
 * 后台登录态只能由前台签发的交接码换出来（见 #85）。
 */
function RedirectToUnifiedLogin() {
  const location = useLocation();
  const returnTo = `${location.pathname}${location.search}`;
  const target = `${USER_WEB_ORIGIN}/login?returnTo=${encodeURIComponent(returnTo)}`;

  useEffect(() => {
    window.location.replace(target);
  }, [target]);

  return (
    <div className="boot-screen">
      <Spin size="large" />
      <Typography.Text type="secondary">正在前往统一登录…</Typography.Text>
    </div>
  );
}

function ContentLoading() {  return (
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
  themeMode,
  onToggleTheme,
}: {
  session: AdminPrincipal;
  onLogout: () => void;
  themeMode: WebThemeName;
  onToggleTheme: () => void;
}) {
  return (
    <AdminShell
      session={session}
      onLogout={onLogout}
      themeMode={themeMode}
      onToggleTheme={onToggleTheme}
    >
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
  const [themeMode, setThemeMode] = useState<WebThemeName>("dark");

  useEffect(() => {
    const initial = readThemeMode();
    setThemeMode(initial);
    document.documentElement.setAttribute("data-theme", initial);
  }, []);

  useEffect(() => {
    document.documentElement.setAttribute("data-theme", themeMode);
    try {
      localStorage.setItem("moyu-admin-theme", themeMode);
    } catch {
      /* 隐私模式写不了 localStorage，只影响记忆，不影响本次主题 */
    }
  }, [themeMode]);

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

  function toggleTheme() {
    setThemeMode((current) => (current === "dark" ? "light" : "dark"));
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
    <ConfigProvider locale={zhCN} theme={buildTheme(themeMode)}>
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
                    <Navigate to="/overview" replace />
                  ) : (
                    <Suspense fallback={<LoginLoading />}>
                      <LoginPage />
                    </Suspense>
                  )
                }
              />
              <Route
                path="/sso-callback"
                element={
                  session ? (
                    <Navigate to="/overview" replace />
                  ) : (
                    <Suspense fallback={<LoginLoading />}>
                      <SsoCallbackPage onLogin={setSession} />
                    </Suspense>
                  )
                }
              />
              <Route
                element={
                  session ? (
                    <ProtectedShell
                      session={session}
                      onLogout={handleLogout}
                      themeMode={themeMode}
                      onToggleTheme={toggleTheme}
                    />
                  ) : (
                    <RedirectToUnifiedLogin />
                  )
                }
              >
                <Route path="/overview" element={<OverviewPage />} />
                <Route path="/licenses" element={<LicensesPage session={session!} />} />
                <Route path="/devices" element={<DevicesPage session={session!} />} />
                <Route path="/principals" element={<PrincipalsPage session={session!} />} />
                <Route path="/key-rotations" element={<KeyRotationsPage session={session!} />} />
                <Route path="/announcements" element={<AnnouncementsPage session={session!} />} />
                <Route path="/feedback" element={<FeedbackPage session={session!} />} />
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
                element={
                  session ? <Navigate to="/overview" replace /> : <RedirectToUnifiedLogin />
                }
              />
            </Routes>
          </BrowserRouter>
        </Refine>
      </AntApp>
    </ConfigProvider>
  );
}

export default App;
