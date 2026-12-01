import type { Metadata } from "next";
import Link from "next/link";

export const metadata: Metadata = {
  title: "隐私政策 — 墨鱼 AI",
  description: "墨鱼 AI 隐私政策：收集哪些信息、为什么收集、保存多久、如何行使权利。",
};

const UPDATED = "2026 年 12 月 1 日";

export default function PrivacyPage() {
  return (
    <div className="container-page section" style={{ paddingTop: 56, maxWidth: 820 }}>
      <p className="eyebrow">法律条款</p>
      <h1 className="h2" style={{ marginTop: 10 }}>隐私政策</h1>
      <p className="meta" style={{ marginTop: 8 }}>生效日期：{UPDATED}</p>

      <div className="prose" style={{ marginTop: 28 }}>
        <p>
          我们只收集完成账号、授权与售后所必需的信息。这份政策说明收集什么、为什么收集、
          保存多久，以及你可以怎么处理。
        </p>

        <h2>一、我们收集的信息</h2>
        <ul>
          <li><strong>账号信息</strong>：邮箱、显示名称、密码哈希（不保存明文密码）。</li>
          <li><strong>授权与设备</strong>：设备标识、宿主版本、授权状态，用于额度校验与换机解绑。</li>
          <li><strong>交易信息</strong>：订单号、套餐、金额、支付状态；不保存银行卡号。</li>
          <li><strong>使用记录</strong>：登录时间、关键操作审计，用于安全排查与纠纷处理。</li>
          <li><strong>反馈内容</strong>：你主动提交的问题描述、联系方式与附件。</li>
        </ul>

        <h2>二、我们不收集什么</h2>
        <p>
          我们不读取你的设计稿内容，不收集宿主软件里的素材，不将你的文件用于模型训练，
          也不向第三方出售个人信息。
        </p>

        <h2>三、信息如何使用</h2>
        <ul>
          <li>完成注册、登录、授权校验与设备管理；</li>
          <li>处理订单、开通订阅、核对支付与开票；</li>
          <li>排查故障、处理投诉与安全事件；</li>
          <li>在去标识化后统计产品使用情况，改进功能。</li>
        </ul>

        <h2>四、保存期限</h2>
        <p>
          账号信息在账号存续期间保存；订单与审计记录按法律与财务要求保存；
          注销账号后，除法律要求保留的记录外，其余信息在合理期限内删除或匿名化。
        </p>

        <h2>五、信息共享</h2>
        <p>
          仅在以下情形共享必要信息：支付渠道完成收款、云服务商提供基础设施、
          司法机关依法要求。除此之外，未经你同意不向第三方提供。
        </p>

        <h2>六、你的权利</h2>
        <p>
          你可以查询、更正个人资料，解绑设备，注销账号，或要求删除非必须保留的信息。
          在 <Link href="/account/profile">个人资料</Link> 中可以直接修改；
          其他请求通过 <Link href="/account/support">反馈入口</Link> 提交。
        </p>

        <h2>七、安全措施</h2>
        <p>
          密码使用不可逆哈希保存；管理后台启用双因素认证与敏感操作二次验证；
          关键操作全量审计。发现异常请立即修改密码并联系我们。
        </p>

        <h2>八、政策更新</h2>
        <p>
          政策更新后会在本页标注生效日期，重大变更通过公告提示。
          继续使用服务即视为接受更新后的政策。
        </p>
      </div>

      <p className="meta" style={{ marginTop: 32 }}>
        另见：<Link href="/legal/terms">用户协议</Link>
      </p>
    </div>
  );
}
