import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { INestApplication } from "@nestjs/common";
import { Test } from "@nestjs/testing";
import { AppModule } from "../src/app.module";
import { NotificationDeliveryWorker } from "../src/notifications/notification-delivery.worker";
import { PrismaService } from "../src/prisma/prisma.service";

// 通知投递 worker 的 e2e：不经过 HTTP，只验证「后台消费」这一段的合同。
// 真正的自动触达走 getNotificationWorker().tick() 之外的路径——定时器，所以用例 1 真的等定时器跑。
const OUTBOX_DIR = path.join(os.tmpdir(), "ds-notify-worker-e2e");
// 故意指向一个已存在的文件：worker 在它下面建 delivered/ 必然失败，用来验证失败分支。
const BROKEN_DIR = path.join(OUTBOX_DIR, "not-a-directory.txt");

interface Harness {
  app: INestApplication;
  prisma: PrismaService;
  worker: NotificationDeliveryWorker;
}

async function boot(options: {
  outboxDir: string;
  enabled: boolean;
  intervalMs?: number;
}): Promise<Harness> {
  // worker 在构造时读环境变量，所以必须在 compile 之前设好。
  process.env.DS_OUTBOX_DIR = options.outboxDir;
  process.env.DS_NOTIFY_WORKER_ENABLED = options.enabled ? "true" : "false";
  process.env.DS_NOTIFY_WORKER_INTERVAL_MS = String(options.intervalMs ?? 50);
  const moduleRef = await Test.createTestingModule({ imports: [AppModule] }).compile();
  const app = moduleRef.createNestApplication();
  await app.init();
  return {
    app,
    prisma: app.get(PrismaService),
    worker: app.get(NotificationDeliveryWorker),
  };
}

async function seedQueued(prisma: PrismaService, id: string, targetId: string): Promise<void> {
  await prisma.notificationOutbox.create({
    data: {
      id,
      channel: "email",
      event: "feedback.submitted",
      recipient: "internal:admin-owner",
      subject: "[DESIGN STUDIO] 新反馈（bug）",
      body: `反馈编号：${targetId}\n分类：bug\n宿主：cdr 25.0.0.230`,
      status: "queued",
      attempts: 1,
      lastAttemptAt: new Date(),
      targetType: "feedback",
      targetId,
      correlationId: `corr-e2e-${id}`,
    },
  });
}

async function waitForDelivered(
  prisma: PrismaService,
  id: string,
  timeoutMs = 5000,
): Promise<string> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const row = await prisma.notificationOutbox.findUnique({ where: { id } });
    // 状态机有中间态 delivering（已被执行者抢占、正在产生副作用）。
    // 只有 delivered / failed 才是终态，不能用「非 queued」糊弄，否则会把中间态当结果。
    if (row && (row.status === "delivered" || row.status === "failed")) return row.status;
    await new Promise((resolve) => setTimeout(resolve, 100));
  }
  const row = await prisma.notificationOutbox.findUnique({ where: { id } });
  return row?.status ?? "missing";
}

describe("通知投递 worker（自动消费）", () => {
  let harness: Harness;

  beforeAll(async () => {
    fs.rmSync(OUTBOX_DIR, { recursive: true, force: true });
    fs.mkdirSync(OUTBOX_DIR, { recursive: true });
    fs.writeFileSync(BROKEN_DIR, "this is a file, not a directory");
    harness = await boot({ outboxDir: OUTBOX_DIR, enabled: true, intervalMs: 50 });
  });

  afterAll(async () => {
    process.env.DS_NOTIFY_WORKER_ENABLED = "false";
    await harness.app.close();
  });

  beforeEach(async () => {
    await harness.prisma.$executeRawUnsafe('TRUNCATE TABLE "NotificationOutbox" CASCADE');
  });

  it("定时器自动把 queued 消费成 delivered，并把 eml 落到 outbox/delivered", async () => {
    await seedQueued(harness.prisma, "ntf_e2e_auto", "fbk_e2e_auto");

    // 不调用 tick()：等 worker 自己的定时器把它消费掉。
    const status = await waitForDelivered(harness.prisma, "ntf_e2e_auto");
    expect(status).toBe("delivered");

    const row = await harness.prisma.notificationOutbox.findUniqueOrThrow({
      where: { id: "ntf_e2e_auto" },
    });
    // 入队算 1 次，成功投递 +1，所以 delivered 记录是 2。
    expect(row.attempts).toBe(2);
    expect(row.lastError).toBeNull();
    expect(row.lastAttemptAt).not.toBeNull();

    const day = row.createdAt.toISOString().slice(0, 10);
    const file = path.join(OUTBOX_DIR, "delivered", day, "ntf_e2e_auto.eml");
    expect(fs.existsSync(file)).toBe(true);
    const eml = fs.readFileSync(file, "utf8");
    expect(eml).toContain("Message-ID: <ntf_e2e_auto@designstudio.local>");
    expect(eml).toContain("X-DS-Target: feedback:fbk_e2e_auto");
    expect(eml).toContain("not a real mailbox");
  });

  it("重复轮次不会重复投递（幂等）", async () => {
    await seedQueued(harness.prisma, "ntf_e2e_idem", "fbk_e2e_idem");
    expect(await waitForDelivered(harness.prisma, "ntf_e2e_idem")).toBe("delivered");

    const again = await harness.worker.tick();
    expect(again.scanned).toBe(0);
    expect(again.delivered).toBe(0);

    const row = await harness.prisma.notificationOutbox.findUniqueOrThrow({
      where: { id: "ntf_e2e_idem" },
    });
    expect(row.status).toBe("delivered");
    expect(row.attempts).toBe(2);
  });
});

describe("通知投递 worker（失败与开关）", () => {
  it("写盘失败时保留 queued、不涨 attempts、记 lastError，且下一轮会重试", async () => {
    const harness = await boot({ outboxDir: BROKEN_DIR, enabled: false });
    try {
      await harness.prisma.$executeRawUnsafe('TRUNCATE TABLE "NotificationOutbox" CASCADE');
      await seedQueued(harness.prisma, "ntf_e2e_fail", "fbk_e2e_fail");

      const first = await harness.worker.tick();
      expect(first.scanned).toBe(1);
      expect(first.delivered).toBe(0);
      expect(first.failed).toBe(1);

      const afterFirst = await harness.prisma.notificationOutbox.findUniqueOrThrow({
        where: { id: "ntf_e2e_fail" },
      });
      expect(afterFirst.status).toBe("queued");
      expect(afterFirst.attempts).toBe(1);
      expect(afterFirst.lastError).toContain("write:");

      const firstAttemptAt = afterFirst.lastAttemptAt!.getTime();
      const second = await harness.worker.tick();
      expect(second.failed).toBe(1);

      const afterSecond = await harness.prisma.notificationOutbox.findUniqueOrThrow({
        where: { id: "ntf_e2e_fail" },
      });
      expect(afterSecond.status).toBe("queued");
      expect(afterSecond.attempts).toBe(1);
      // 第二轮重新尝试过：lastAttemptAt 往前走。
      expect(afterSecond.lastAttemptAt!.getTime()).toBeGreaterThanOrEqual(firstAttemptAt);
      expect(fs.existsSync(path.join(BROKEN_DIR, "delivered"))).toBe(false);
    } finally {
      await harness.app.close();
    }
  });

  it("DS_NOTIFY_WORKER_ENABLED=false 时定时器不启动，记录保持 queued", async () => {
    const harness = await boot({ outboxDir: OUTBOX_DIR, enabled: false, intervalMs: 50 });
    try {
      await harness.prisma.$executeRawUnsafe('TRUNCATE TABLE "NotificationOutbox" CASCADE');
      await seedQueued(harness.prisma, "ntf_e2e_off", "fbk_e2e_off");

      // 给定时器足够的触发窗口：若开关失效，50ms 内必然被消费。
      await new Promise((resolve) => setTimeout(resolve, 600));
      const row = await harness.prisma.notificationOutbox.findUniqueOrThrow({
        where: { id: "ntf_e2e_off" },
      });
      expect(row.status).toBe("queued");
      expect(row.attempts).toBe(1);
    } finally {
      await harness.app.close();
    }
  });
});

describe("通知投递 worker（多执行者竞争与回收）", () => {
  it("两个执行者同时跑同一批：每条只被投递一次，副作用文件不重复", async () => {
    const harness = await boot({ outboxDir: OUTBOX_DIR, enabled: false });
    try {
      await harness.prisma.$executeRawUnsafe('TRUNCATE TABLE "NotificationOutbox" CASCADE');
      const ids = Array.from({ length: 8 }, (_, i) => `ntf_e2e_race_${i}`);
      for (const id of ids) await seedQueued(harness.prisma, id, `fbk_e2e_race_${id}`);

      // 第二个执行者与第一个共用同一个数据库连接：等价于同库两个实例同时消费。
      const rival = new NotificationDeliveryWorker(harness.prisma);
      const [left, right] = await Promise.all([harness.worker.tick(), rival.tick()]);

      // 谁抢到多少不重要，重要的是合计恰好 8 条：没有一条被两个执行者同时投递。
      expect(left.delivered + right.delivered).toBe(ids.length);

      const rows = await harness.prisma.notificationOutbox.findMany({ where: { id: { in: ids } } });
      expect(rows).toHaveLength(ids.length);
      expect(rows.every((r) => r.status === "delivered")).toBe(true);
      expect(rows.every((r) => r.attempts === 2)).toBe(true);

      const found: string[] = [];
      const walk = (dir: string): void => {
        if (!fs.existsSync(dir)) return;
        for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
          const full = path.join(dir, entry.name);
          if (entry.isDirectory()) walk(full);
          else if (ids.includes(entry.name.replace(/\.eml$/, ""))) found.push(full);
        }
      };
      walk(path.join(OUTBOX_DIR, "delivered"));
      expect(found).toHaveLength(ids.length);
    } finally {
      await harness.app.close();
    }
  });

  it("卡在 delivering 超过阈值的记录会被回收并重新投递", async () => {
    const harness = await boot({ outboxDir: OUTBOX_DIR, enabled: false });
    try {
      await harness.prisma.$executeRawUnsafe('TRUNCATE TABLE "NotificationOutbox" CASCADE');
      await seedQueued(harness.prisma, "ntf_e2e_stale", "fbk_e2e_stale");
      // 模拟"执行者抢到后进程被杀"：状态 delivering、lastAttemptAt 在 10 分钟前。
      await harness.prisma.notificationOutbox.update({
        where: { id: "ntf_e2e_stale" },
        data: { status: "delivering", lastAttemptAt: new Date(Date.now() - 10 * 60_000) },
      });

      const result = await harness.worker.tick();
      expect(result.recovered).toBe(1);
      expect(result.delivered).toBe(1);

      const row = await harness.prisma.notificationOutbox.findUniqueOrThrow({
        where: { id: "ntf_e2e_stale" },
      });
      expect(row.status).toBe("delivered");
      expect(row.attempts).toBe(2);
      expect(row.lastError).toBeNull();
    } finally {
      await harness.app.close();
    }
  });
});
