import type { Metadata } from "next";
import Link from "next/link";

export const metadata: Metadata = {
  title: "用户协议 — 墨鱼 AI",
  description: "墨鱼 AI 用户协议：账号、授权、订阅、使用边界与责任说明。",
};

const UPDATED = "2026 年 12 月 1 日";

export default function TermsPage() {
  return (
    <div className="container-page section" style={{ paddingTop: 56, maxWidth: 820 }}>
      <p className="eyebrow">法律条款</p>
      <h1 className="h2" style={{ marginTop: 10 }}>用户协议</h1>
      <p className="meta" style={{ marginTop: 8 }}>生效日期：{UPDATED}</p>

      <div className="prose" style={{ marginTop: 28 }}>
        <p>
          本协议是你与墨鱼 AI（下称“我们”）之间关于使用墨鱼软件、网站与相关服务的约定。
          注册账号或使用服务，即表示你已阅读并同意本协议。
        </p>

        <h2>一、账号</h2>
        <p>
          你需要提供真实、可用的邮箱注册账号，并妥善保管密码与验证信息。
          账号下的操作视为你本人的操作；发现异常登录应立即修改密码并联系我们。
        </p>
        <p>
          一个账号可供你本人使用。未经我们书面同意，不得转售、出租、共享账号或代他人批量注册。
        </p>

        <h2>二、授权与订阅</h2>
        <p>
          插件授权按账号与设备额度管理。套餐价格、包含模块、设备数量与有效期以下单时服务端展示为准。
        </p>
        <p>
          订阅到期后，付费模块停止使用，免费模块仍可使用。当前版本不自动续费，续费需你主动下单。
        </p>

        <h2>三、使用边界</h2>
        <p>你承诺不利用墨鱼从事以下行为：</p>
        <ul>
          <li>破解、反编译、绕过授权或设备限制；</li>
          <li>批量抓取、爬取服务端数据或干扰服务稳定；</li>
          <li>上传或处理违反法律法规、侵犯他人权利的内容；</li>
          <li>将授权凭证、安装包或账号用于未经许可的商业分发。</li>
        </ul>
        <p>违反上述约定，我们有权暂停或终止账号，并保留追究责任的权利。</p>

        <h2>四、知识产权</h2>
        <p>
          墨鱼软件、网站、商标与文档的权利归我们所有。你通过插件处理的原始文件与成果归你所有，
          我们不会主张权利，也不会将你的设计稿用于训练或对外提供。
        </p>

        <h2>五、服务变更与中断</h2>
        <p>
          我们会尽量提前公告维护与重大变更。因不可抗力、网络故障、第三方服务异常导致的中断，
          我们会尽快恢复，但不承担由此产生的间接损失。
        </p>

        <h2>六、退款</h2>
        <p>
          未产生授权使用的订阅，可在下单后 7 天内申请退款；已使用的订单按实际使用情况处理。
          具体以订单页与客服确认为准。
        </p>

        <h2>七、协议更新与联系方式</h2>
        <p>
          协议更新后会在本页标注生效日期，重大变更会通过公告提示。继续使用即视为接受更新后的协议。
          有异议可通过 <Link href="/account/support">反馈入口</Link> 联系我们。
        </p>
      </div>

      <p className="meta" style={{ marginTop: 32 }}>
        另见：<Link href="/legal/privacy">隐私政策</Link>
      </p>
    </div>
  );
}
