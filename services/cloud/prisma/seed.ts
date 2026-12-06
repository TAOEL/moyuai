import { createHash } from "node:crypto";
import { PrismaClient } from "@prisma/client";
import { loadEnv } from "../src/config";
import { MODULE_SEED, PLAN_SEED } from "../src/catalog/module-catalog";
import { PAGE_CONFIG_SEED } from "../src/catalog/page-config-seed";
import { MARKET_CATEGORY_SEED, MARKET_PROFILE_SEED } from "../src/market/market-catalog";

loadEnv();

const prisma = new PrismaClient();

const DEFAULT_ENTITLEMENTS = [
  { key: "core.app", value: true },
  { key: "host.bridge", value: true },
  { key: "host.cdr", value: true },
  { key: "host.photoshop", value: true },
  { key: "host.illustrator", value: true },
  { key: "module.layout.basic", value: true },
  { key: "max.objects", value: 1000 },
];

async function main(): Promise<void> {
  /*
   * 硬约束（管理员入口 #79 落地后）：
   * 1) seed 绝不创建管理员（不带 User/AdminPrincipal），管理员只能走「浏览器首次初始化」或 CLI；
   *    否则任何环境跑一次 seed 就会凭空多出一个不知道密码的 owner。
   * 2) seed 绝不写 `admin.demoModeEnabled`，演示模式只能由后台开关打开，也不要把演示账号写进这里。
   * 3) seed 不碰 AdminBootstrapState，迁移 20261206170000 已按「库里是否有 active 管理员」补齐完成标记。
   */
  const productId = process.env.DEFAULT_PRODUCT_ID ?? "prod_moyu";
  const productCode = process.env.DEFAULT_PRODUCT_CODE ?? "moyu";
  const activationCode = process.env.SEED_ACTIVATION_CODE ?? "ACT-EXAMPLE-ONLY";

  for (const module of MODULE_SEED) {
    await prisma.module.upsert({
      where: { key: module.key },
      update: {
        name: module.name,
        host: module.host,
        description: module.description,
        free: module.free,
        trialDays: module.trialDays,
        commandsJson: module.commands,
        status: "active",
        sortOrder: module.sortOrder,
      },
      create: {
        key: module.key,
        name: module.name,
        host: module.host,
        description: module.description,
        free: module.free,
        trialDays: module.trialDays,
        commandsJson: module.commands,
        status: "active",
        sortOrder: module.sortOrder,
      },
    });
  }

  for (const category of MARKET_CATEGORY_SEED) {
    await prisma.moduleCategory.upsert({
      where: { key: category.key },
      update: { name: category.name, sortOrder: category.sortOrder, status: "active" },
      create: { key: category.key, name: category.name, sortOrder: category.sortOrder, status: "active" },
    });
  }

  for (const profile of MARKET_PROFILE_SEED) {
    await prisma.moduleMarketProfile.upsert({
      where: { moduleKey: profile.moduleKey },
      update: {
        categoryKey: profile.categoryKey,
        summary: profile.summary,
        tagsJson: profile.tags,
        detailMarkdown: profile.detailMarkdown,
        featured: profile.featured,
        sortOrder: profile.sortOrder,
        status: "published",
        publishedAt: new Date(),
      },
      create: {
        moduleKey: profile.moduleKey,
        categoryKey: profile.categoryKey,
        summary: profile.summary,
        tagsJson: profile.tags,
        screenshotsJson: [],
        detailMarkdown: profile.detailMarkdown,
        featured: profile.featured,
        sortOrder: profile.sortOrder,
        status: "published",
        publishedAt: new Date(),
      },
    });
  }

  for (const plan of PLAN_SEED) {
    await prisma.plan.upsert({
      where: { id: plan.id },
      update: {
        code: plan.code,
        name: plan.name,
        description: plan.description,
        status: "active",
        priceCents: plan.priceCents,
        currency: plan.currency,
        periodDays: plan.periodDays,
        permanent: plan.permanent ?? false,
        deviceLimit: plan.deviceLimit,
      },
      create: {
        id: plan.id,
        code: plan.code,
        name: plan.name,
        description: plan.description,
        status: "active",
        priceCents: plan.priceCents,
        currency: plan.currency,
        periodDays: plan.periodDays,
        permanent: plan.permanent ?? false,
        deviceLimit: plan.deviceLimit,
      },
    });
    await prisma.planModule.deleteMany({ where: { planId: plan.id } });
    await prisma.planModule.createMany({
      data: plan.modules.map((moduleKey) => ({ planId: plan.id, moduleKey })),
    });
  }

  await prisma.product.upsert({
    where: { id: productId },
    update: {
      code: productCode,
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: DEFAULT_ENTITLEMENTS,
    },
    create: {
      id: productId,
      code: productCode,
      name: "墨鱼 AI",
      status: "active",
      defaultEntitlements: DEFAULT_ENTITLEMENTS,
    },
  });

  const codeHash = createHash("sha256").update(activationCode, "utf8").digest("hex");
  await prisma.activationCode.upsert({
    where: { codeHash },
    update: { productId },
    create: {
      id: `ac_${codeHash.slice(0, 24)}`,
      codeHash,
      productId,
      status: "available",
    },
  });

  /*
   * 初始页面库只负责“把业务口径变成可查数据”。
   * 生产环境后续会由真实配置覆盖；这里不删用户后来新增的页面，避免 seed 变成破坏性操作。
   */
  const initialPublishedAt = new Date("2026-11-25T03:42:00.000Z");
  for (const page of PAGE_CONFIG_SEED) {
    const legacyPageData = {
      area: page.area,
      route: page.route,
      name: page.name,
      description: page.description,
      status: page.status,
      template: page.template,
      navKey: page.navKey,
      seoTitle: page.seoTitle,
      seoDescription: page.seoDescription,
      sortOrder: page.sortOrder,
      publishedAt: page.status === "published" ? initialPublishedAt : null,
    };
    await prisma.pageConfigPage.upsert({
      where: { id: page.id },
      // 新注册字段只在创建时初始化，重复 seed 不覆盖后续代码同步或 Admin 管理结果。
      update: legacyPageData,
      create: {
        id: page.id,
        ...legacyPageData,
        pageKey: page.pageKey,
        pageType: page.pageType,
        enabled: page.status === "published",
        accessPolicy: page.accessPolicy,
        registrationStatus: "unverified",
        registrySyncedAt: null,
      },
    });
    if (page.navKey) {
      await prisma.pageConfigNavItem.upsert({
        where: { id: `pcn_${page.pageKey}_${page.navKey}_main` },
        // 导航名称、分组、排序和显示状态以后归 Admin 管理，seed 只补缺失项。
        update: {},
        create: {
          id: `pcn_${page.pageKey}_${page.navKey}_main`,
          pageId: page.id,
          navKey: page.navKey,
          groupKey: "main",
          label: page.name,
          sortOrder: page.sortOrder,
          visible: true,
        },
      });
    }
    for (const block of page.blocks) {
      await prisma.pageConfigBlock.upsert({
        where: {
          pageId_blockKey: { pageId: page.id, blockKey: block.blockKey },
        },
        update: {
          label: block.label,
          blockType: block.blockType,
          dataBound: block.dataBound ?? false,
          sortOrder: block.sortOrder,
        },
        create: {
          id: `${page.id}_${block.blockKey}`,
          pageId: page.id,
          blockKey: block.blockKey,
          label: block.label,
          blockType: block.blockType,
          enabled: block.enabled,
          dataBound: block.dataBound ?? false,
          sortOrder: block.sortOrder,
        },
      });
    }
  }

  // eslint-disable-next-line no-console
  console.log(`Seeded product ${productId} and activation code ${activationCode}`);
}

main()
  .catch((error) => {
    // eslint-disable-next-line no-console
    console.error(error);
    process.exitCode = 1;
  })
  .finally(async () => {
    await prisma.$disconnect();
  });
