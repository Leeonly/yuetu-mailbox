import { View, Text } from '@tarojs/components'
import Taro, { useDidShow } from '@tarojs/taro'
import { useState } from 'react'
import { MOOD_LABEL, formatTime, listMine, useMock, type Letter } from '../../services/api'
import './index.scss'

export default function Mine() {
  const [letters, setLetters] = useState<Letter[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = async () => {
    setLoading(true)
    setError('')
    try {
      const data = await listMine()
      setLetters(data.items)
    } catch (err) {
      setError(err instanceof Error ? err.message : '加载失败，请稍后再试')
    } finally {
      setLoading(false)
    }
  }

  useDidShow(() => {
    load()
  })

  return (
    <View className='mine'>
      <View className='mine__header'>
        <Text className='mine__title'>我的投递</Text>
        <Text className='mine__subtitle'>你寄出的每一封，都留在这里{useMock ? '（预览数据，仅本次会话有效）' : ''}</Text>
      </View>

      {loading && <Text className='mine__hint'>正在翻找你的信…</Text>}

      {!loading && error && <Text className='mine__hint'>{error}</Text>}

      {!loading && !error && letters.length === 0 && (
        <View className='mine__empty'>
          <Text className='mine__empty-text'>还没有寄出过信，写一封试试吧</Text>
          <View className='mine__empty-btn' onClick={() => Taro.navigateTo({ url: '/pages/write/index' })}>
            <Text className='mine__empty-btn-text'>写一封信</Text>
          </View>
        </View>
      )}

      {letters.map(letter => (
        <View
          key={letter.id}
          className='mine-card'
          onClick={() => Taro.navigateTo({ url: `/pages/detail/index?id=${letter.id}` })}
        >
          <View className='mine-card__top'>
            <Text className='mine-card__time'>{formatTime(letter.createdAt)}</Text>
            <View className={`mood-tag mood-tag--${letter.mood}`}>
              <Text className='mood-tag__text'>{MOOD_LABEL[letter.mood] || '心情'}</Text>
            </View>
          </View>
          <Text className='mine-card__content'>{letter.content}</Text>
          <Text className='mine-card__stat'>{letter.likeCount} 人收下 · {letter.replyCount} 封回信</Text>
        </View>
      ))}

      <View className='mine__footer' onClick={() => Taro.navigateTo({ url: '/pages/agreement/index' })}>
        <Text className='mine__footer-text'>用户协议与隐私政策</Text>
      </View>
    </View>
  )
}
