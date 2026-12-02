import { Body, Controller, Get, Headers, Post, Query, Req, UseGuards } from "@nestjs/common";
import type { AuthenticatedRequest, AuthenticatedUser } from "../common/access-token.guard";
import { AccessTokenGuard } from "../common/access-token.guard";
import { DeviceSessionGuard } from "../common/device-session.guard";
import { CurrentUser } from "../common/current-user.decorator";
import { AnnouncementsQueryDto, FeedbackCreateDto, ReleasesQueryDto } from "./ops.dto";
import { AnnouncementsService } from "./announcements.service";
import { FeedbackService } from "./feedback.service";
import { ReleasesService } from "./releases.service";

function correlationOf(request: AuthenticatedRequest): string {
  return request.correlationId ?? "corr-unknown";
}

@Controller()
@UseGuards(AccessTokenGuard)
export class OpsController {
  constructor(
    private readonly releases: ReleasesService,
    private readonly announcements: AnnouncementsService,
    private readonly feedback: FeedbackService,
  ) {}

  @Get("releases")
  @UseGuards(DeviceSessionGuard)
  releasesList(
    @Query() query: ReleasesQueryDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.releases.list(user.userId, query, correlationOf(request));
  }

  @Get("announcements")
  @UseGuards(DeviceSessionGuard)
  announcementsList(
    @Query() query: AnnouncementsQueryDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
  ) {
    return this.announcements.list(user.userId, query.productId, correlationOf(request));
  }

  @Post("feedback")
  @UseGuards(DeviceSessionGuard)
  feedbackCreate(
    @Body() body: FeedbackCreateDto,
    @CurrentUser() user: AuthenticatedUser,
    @Req() request: AuthenticatedRequest,
    @Headers("idempotency-key") idempotencyKey?: string,
  ) {
    return this.feedback.create(user.userId, body, idempotencyKey, correlationOf(request));
  }
}
