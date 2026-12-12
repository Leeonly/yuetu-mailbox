import { View, Text, Textarea } from '@tarojs/components'
import Taro from '@tarojs/taro'
import { useState } from 'react'
import { MOODS, createLetter, type MoodKey } from '../../services/api'
import './index.scss'

const MOOD_OPTIONS = MOODS.filter(item => item.key !== 'all') as Array<{ key: MoodKey; label: string }>

export default function Write() {
  const [content, setContent] = useState('')
  const [mood, setMood] = useState<MoodKey>('calm')
  const [submitting, setSubmitting] = useState(false)
  const [tipsOpen, setTipsOpen] = useState(false)

  const handleSubmit = async () => {
    const value = content.trim()
    if (value.length < 5) {
      Taro.showToast({ title: '再多写几个字吧', icon: 'none' })
      return
    }
    if (submitting) {
      return
    }

    setSubmitting(true)
    try {
      await createLetter({ content: value, mood })
      Taro.showToast({ title: '已经投进信箱', icon: 'success' })
      setTimeout(() => {
        Taro.navigateBack()
      }, 600)
    } catch (err) {
      Taro.showToast({
        title: err instanceof Error ? err.message : '投递失败，请稍后再试',
        icon: 'none'
      })
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <View className='write'>
      <View className='write__intro'>
        <Text className='write__title'>写给素不相识的人</Text>
        <Text className='write__desc'>这封信会出现在信箱墙上，被路过的人读到。不留下名字，只留下心情。</Text>
      </View>

      <View className='guide'>
        <View className='guide__head' onClick={() => setTipsOpen(!tipsOpen)}>
          <Text className='guide__title'>写之前，先看一眼</Text>
          <Text className='guide__toggle'>{tipsOpen ? '收起' : '展开'}</Text>
        </View>
        {tipsOpen && (
          <View className='guide__body'>
            <Text className='guide__item'>适合写什么：具体发生的事 + 你当时的真实感受，越具体越容易被读懂。</Text>
            <Text className='guide__item'>不要写什么：真实姓名、联系方式、住址、学校、公司、证件号码，以及他人的隐私。</Text>
            <Text className='guide__item'>投递之后这封信会公开可见，路过的陌生人都能读到。</Text>
            <Text className='guide__item'>不符合内容规范（人身攻击、广告导流、涉及隐私等）的信件会被隐藏。</Text>
          </View>
        )}
      </View>

      <View className='paper'>
        <Textarea
          className='paper__input'
          value={content}
          placeholder='今天发生了什么？想对谁说一句什么话？'
          placeholderClass='paper__placeholder'
          maxlength={1000}
          autoHeight
          onInput={event => setContent(event.detail.value)}
        />
        <View className='paper__footer'>
          <Text className='paper__count'>{content.length} / 1000</Text>
        </View>
      </View>

      <View className='write__mood'>
        <Text className='write__label'>此刻的心情</Text>
        <View className='write__moods'>
          {MOOD_OPTIONS.map(item => (
            <View
              key={item.key}
              className={mood === item.key ? 'write__mood-item write__mood-item--active' : 'write__mood-item'}
              onClick={() => setMood(item.key)}
            >
              <Text className='write__mood-text'>{item.label}</Text>
            </View>
          ))}
        </View>
      </View>

      <View
        className={submitting ? 'write__submit write__submit--busy' : 'write__submit'}
        onClick={handleSubmit}
      >
        <Text className='write__submit-text'>{submitting ? '正在投递…' : '投进信箱'}</Text>
      </View>

      <View className='crisis'>
        <Text className='crisis__title'>如果你现在很难撑住</Text>
        <Text className='crisis__body'>树洞会听，但它不能替代专业帮助。如果你正被强烈的情绪困住，或出现了伤害自己的念头，请先联系身边可信的人，也可以拨打心理援助热线：</Text>
        <Text className='crisis__phone'>全国 12356（心理援助热线）</Text>
        <Text className='crisis__phone'>北京 010-82951332</Text>
        <Text className='crisis__note'>情况紧急时请拨打 120 或前往最近的医院急诊。你值得被认真地接住。</Text>
      </View>
    </View>
  )
}
