-- T-ADMIN-11：订阅发放时固化套餐快照，后续改价/改名/改模块不影响历史订阅展示。
ALTER TABLE "Subscription" ADD COLUMN "planSnapshot" JSONB;
