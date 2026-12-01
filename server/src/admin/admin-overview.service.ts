import { Injectable } from "@nestjs/common";
import { PrismaService } from "../prisma/prisma.service";

/*
 * 后台首页的只读聚合。这里只做 count / sum / 最近 N 条，
 * 不把明细全量拉回来，避免首页一打开就把订单表和审计表扫一遍。
 */
@Injectable()
export class AdminOverviewService {
  constructor(private readonly prisma: PrismaService) {}

  async get() {
    const [
      usersTotal,
      usersActive,
      usersDisabled,
      ordersTotal,
      ordersPending,
      ordersPaid,
      revenue,
      subscriptionsActive,
      licensesTotal,
      licensesActive,
      devicesTotal,
      devicesActive,
      feedbackOpen,
      feedbackTotal,
      announcementsActive,
      announcementsTotal,
      releasesPublished,
      products,
      recentOrders,
      recentAudit,
    ] = await Promise.all([
      this.prisma.user.count(),
      this.prisma.user.count({ where: { status: "active" } }),
      this.prisma.user.count({ where: { status: "disabled" } }),
      this.prisma.order.count(),
      this.prisma.order.count({ where: { status: "pending" } }),
      this.prisma.order.count({ where: { status: "paid" } }),
      this.prisma.order.aggregate({
        where: { status: "paid" },
        _sum: { amountCents: true },
      }),
      this.prisma.subscription.count({ where: { status: "active" } }),
      this.prisma.license.count(),
      this.prisma.license.count({ where: { status: "active" } }),
      this.prisma.device.count(),
      this.prisma.device.count({ where: { status: "active" } }),
      this.prisma.feedback.count({ where: { status: "open" } }),
      this.prisma.feedback.count(),
      this.prisma.announcement.count({ where: { status: "active" } }),
      this.prisma.announcement.count(),
      this.prisma.release.count({ where: { status: "published" } }),
      this.prisma.product.findMany({
        orderBy: { code: "asc" },
        select: { id: true, code: true, name: true },
      }),
      this.prisma.order.findMany({
        orderBy: { createdAt: "desc" },
        take: 5,
        select: {
          id: true,
          status: true,
          amountCents: true,
          currency: true,
          createdAt: true,
          paidAt: true,
          plan: { select: { code: true, name: true } },
          user: { select: { email: true } },
        },
      }),
      this.prisma.auditEvent.findMany({
        orderBy: { createdAt: "desc" },
        take: 6,
        select: {
          id: true,
          actorId: true,
          action: true,
          targetType: true,
          targetId: true,
          correlationId: true,
          createdAt: true,
        },
      }),
    ]);

    return {
      generatedAt: new Date().toISOString(),
      users: { total: usersTotal, active: usersActive, disabled: usersDisabled },
      orders: {
        total: ordersTotal,
        pending: ordersPending,
        paid: ordersPaid,
        revenueCents: revenue._sum.amountCents ?? 0,
      },
      subscriptions: { active: subscriptionsActive },
      licenses: { total: licensesTotal, active: licensesActive },
      devices: { total: devicesTotal, active: devicesActive },
      feedback: { open: feedbackOpen, total: feedbackTotal },
      announcements: { active: announcementsActive, total: announcementsTotal },
      releases: { published: releasesPublished },
      products,
      recentOrders,
      recentAudit,
    };
  }
}
