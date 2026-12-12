import { View, Text, ScrollView } from '@tarojs/components'
import './index.scss'

const SECTIONS = [
  {
    title: '一、关于悦途信箱',
    body: '悦途信箱是一个匿名投递与公开阅读的小程序。你可以写下心情投进信箱，也可以读到陌生人寄出的信并回信。所有信件默认公开可见，投递前请确认你愿意让陌生人读到这些内容。'
  },
  {
    title: '二、内容规范',
    body: '禁止发布违法违规、色情低俗、暴力血腥、人身攻击、广告导流、涉及他人隐私或未经证实的指控等内容。我们会对投递与回信内容进行安全检测，不符合规范的内容将被拒绝或被隐藏。'
  },
  {
    title: '三、匿名与责任',
    body: '信件以随机花名展示，不展示微信昵称与头像。但请理解：匿名不等于无责任，你仍需对自己发布的内容负责。因发布违法内容产生的后果由发布者自行承担。'
  },
  {
    title: '四、举报与处理',
    body: '每封信的详情页提供举报入口。收到举报后我们会核查，对违规内容做隐藏处理，情节严重的将限制相关用户的使用。'
  },
  {
    title: '五、我们收集的信息',
    body: '为了区分「我的投递」与点赞状态，我们会保存你的微信用户标识（openid），以及你主动填写的信件内容、心情标签、点赞与回信记录、举报记录。我们不收集你的手机号、位置、通讯录、相册等信息。'
  },
  {
    title: '六、信息的使用与保存',
    body: '上述信息仅用于提供投递、阅读、点赞、回信与内容治理功能，不会出售或提供给第三方。数据存储于微信云托管与云数据库，保存期限为实现上述功能所必需的期间。'
  },
  {
    title: '七、你的权利',
    body: '你可以随时停止使用本小程序，并联系我们删除你投递的信件与相关记录。删除后信件将从信箱墙移除。'
  },
  {
    title: '八、免责说明与情绪危机提示',
    body: '信箱中的内容均由用户自行发布，不代表本小程序的立场。请勿依据陌生人来信作出重大决定。如果你现在很难撑住，请联系身边可信的人，或拨打心理援助热线：全国 12356（心理援助热线）、北京 010-82951332。悦途信箱只是倾听的地方，不能替代专业帮助；情况紧急时请拨打 120 或前往最近的医院急诊。'
  }
]

export default function Agreement() {
  return (
    <ScrollView className='agreement' scrollY>
      <View className='agreement__head'>
        <Text className='agreement__title'>用户协议与隐私政策</Text>
        <Text className='agreement__date'>更新日期：2026 年 12 月 12 日</Text>
      </View>

      {SECTIONS.map(section => (
        <View key={section.title} className='agreement__section'>
          <Text className='agreement__section-title'>{section.title}</Text>
          <Text className='agreement__section-body'>{section.body}</Text>
        </View>
      ))}

      <View className='agreement__tail'>
        <Text className='agreement__tail-text'>继续使用悦途信箱，即表示你已阅读并同意以上条款。</Text>
      </View>
    </ScrollView>
  )
}
