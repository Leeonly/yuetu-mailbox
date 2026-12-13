import { View, Text, ScrollView, Image } from '@tarojs/components'
import Taro, { useDidShow, usePullDownRefresh, useShareAppMessage, useShareTimeline } from '@tarojs/taro'
import { useCallback, useState } from 'react'
import { MOODS, MOOD_LABEL, formatTime, listLetters, useMock, type Letter } from '../../services/api'
import logo from '../../assets/logo.png'
import './index.scss'

export default function Index() {
  const [mood, setMood] = useState('all')
  const [letters, setLetters] = useState<Letter[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')

  const load = useCallback(async (nextMood: string) => {
    setLoading(true)
    setError('')
    try {
      const data = await listLetters({ mood: nextMood, page: 1, pageSize: 20 })
      setLetters(data.items)
    } catch (err) {
      setError(err instanceof Error ? err.message : '加载失败，请稍后再试')
      setLetters([])
    } finally {
      setLoading(false)
    }
  }, [])

  useDidShow(() => {
    load(mood)
  })

  usePullDownRefresh(async () => {
    await load(mood)
    Taro.stopPullDownRefresh()
  })

  // 转发给好友或群聊
  useShareAppMessage(() => ({
    title: '悦途信箱 · 有些话，说给陌生人听',
    path: '/pages/index/index'
  }))

  // 分享到朋友圈
  useShareTimeline(() => ({
    title: '悦途信箱 · 有些话，说给陌生人听'
  }))

  const handleMood = (key: string) => {
    setMood(key)
    load(key)
  }

  const openLetter = (id: number) => {
    Taro.navigateTo({ url: `/pages/detail/index?id=${id}` })
  }

  return (
    <View className='wall'>
      <View className='wall__header'>
        <View className='wall__brand'>
          <Image className='wall__logo' src={logo} mode='aspectFill' />
          <View className='wall__brand-text'>
            <Text className='wall__title'>悦途信箱</Text>
            <Text className='wall__subtitle'>把心事投进旅途里的信箱，总有人会替你收下</Text>
            {useMock && <Text className='wall__badge'>预览数据</Text>}
          </View>
        </View>
      </View>

      <ScrollView className='mood-bar' scrollX enableFlex>
        <View className='mood-bar__inner'>
          {MOODS.map(item => (
            <View
              key={item.key}
              className={mood === item.key ? 'mood-chip mood-chip--active' : 'mood-chip'}
              onClick={() => handleMood(item.key)}
            >
              <Text className='mood-chip__text'>{item.label}</Text>
            </View>
          ))}
        </View>
      </ScrollView>

      {loading && (
        <View className='wall__hint'>
          <Text className='wall__hint-text'>正在打开信箱…</Text>
        </View>
      )}

      {!loading && error && (
        <View className='wall__hint'>
          <Text className='wall__hint-text'>{error}</Text>
          <View className='wall__retry' onClick={() => load(mood)}>
            <Text className='wall__retry-text'>重新打开</Text>
          </View>
        </View>
      )}

      {!loading && !error && letters.length === 0 && (
        <View className='wall__hint'>
          <Text className='wall__hint-text'>这个信箱还是空的，做第一个投信的人吧</Text>
        </View>
      )}

      <View className='letter-list'>
        {letters.map(letter => (
          <View key={letter.id} className='letter-card' onClick={() => openLetter(letter.id)}>
            <View className='letter-card__top'>
              <Text className='letter-card__nickname'>{letter.nickname}</Text>
              <View className={`mood-tag mood-tag--${letter.mood}`}>
                <Text className='mood-tag__text'>{MOOD_LABEL[letter.mood] || '心情'}</Text>
              </View>
            </View>
            <Text className='letter-card__content'>{letter.content}</Text>
            <View className='letter-card__meta'>
              <Text className='letter-card__time'>{formatTime(letter.createdAt)}</Text>
              <View className='letter-card__stats'>
                <Text className='letter-card__stat'>{letter.likeCount} 人收下</Text>
                <Text className='letter-card__stat'>{letter.replyCount} 封回信</Text>
              </View>
            </View>
          </View>
        ))}
      </View>

      <View className='wall__fab' onClick={() => Taro.navigateTo({ url: '/pages/write/index' })}>
        <Text className='wall__fab-text'>写一封信</Text>
      </View>
    </View>
  )
}
