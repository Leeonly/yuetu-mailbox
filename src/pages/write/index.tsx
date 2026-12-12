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
    </View>
  )
}
