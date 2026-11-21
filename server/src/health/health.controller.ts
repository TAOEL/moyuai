import { Controller, Get } from "@nestjs/common";

@Controller("health")
export class HealthController {
  @Get()
  health(): { status: string; service: string; time: string } {
    return { status: "ok", service: "designstudio-cloud", time: new Date().toISOString() };
  }
}
