import { View, Text, Input } from '@tarojs/components'
import Taro, { useLoad, useRouter, useShareAppMessage, useShareTimeline } from '@tarojs/taro'
import { useState } from 'react'
import {
  MOOD_LABEL,
  createReply,
  formatTime,
  getLetter,
  reportLetter,
  toggleLike,
  type LetterDetail
} from '../../services/api'
import './index.scss'

export default function Detail() {
  const router = useRouter()
  const letterId = Number(router.params.id)

  const [detail, setDetail] = useState<LetterDetail | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [replyText, setReplyText] = useState('')
  const [likeBusy, setLikeBusy] = useState(false)
  const [sending, setSending] = useState(false)

  const load = async () => {
    setLoading(true)
    setError('')
    try {
      const data = await getLetter(letterId)
      setDetail(data)
    } catch (err) {
      setError(err instanceof Error ? err.message : '这封信打不开了')
    } finally {
      setLoading(false)
    }
  }

  useLoad(() => {
    if (!letterId) {
      setError('没有找到这封信')
      setLoading(false)
      return
    }
    load()
  })

  // 分享标题取信件正文前 24 个字，超出部分用省略号
  const shareText = detail ? detail.letter.content : ''
  const shareTitle = shareText.length > 24 ? `${shareText.slice(0, 24)}…` : shareText

  // 转发给好友或群聊，路径带上信件 id，从分享链接进入可按 id 正常加载详情
  useShareAppMessage(() => ({
    title: shareTitle || '悦途信箱 · 有些话，说给陌生人听',
    path: '/pages/detail/index?id=' + (detail ? detail.letter.id : letterId)
  }))

  // 分享到朋友圈
  useShareTimeline(() => ({
    title: shareTitle || '悦途信箱 · 有些话，说给陌生人听'
  }))

  const handleLike = async () => {
    if (!detail || likeBusy) {
      return
    }
    setLikeBusy(true)
    try {
      const result = await toggleLike(detail.letter.id)
      setDetail({
        ...detail,
        letter: { ...detail.letter, liked: result.liked, likeCount: result.likeCount }
      })
    } catch (err) {
      Taro.showToast({ title: err instanceof Error ? err.message : '操作失败', icon: 'none' })
    } finally {
      setLikeBusy(false)
    }
  }

  const handleReply = async () => {
    if (!detail) {
      return
    }
    const value = replyText.trim()
    if (!value) {
      Taro.showToast({ title: '写一句回信吧', icon: 'none' })
      return
    }
    if (sending) {
      return
    }

    setSending(true)
    try {
      await createReply(detail.letter.id, value)
      setReplyText('')
      await load()
      Taro.showToast({ title: '回信已送达', icon: 'success' })
    } catch (err) {
      Taro.showToast({ title: err instanceof Error ? err.message : '回信失败', icon: 'none' })
    } finally {
      setSending(false)
    }
  }

  const handleReport = async () => {
    if (!detail) {
      return
    }
    try {
      const result = await Taro.showActionSheet({
        itemList: ['广告或骚扰', '不友善内容', '其他']
      })
      const reasons = ['广告或骚扰', '不友善内容', '其他']
      await reportLetter(detail.letter.id, reasons[result.tapIndex] || '其他')
      Taro.showToast({ title: '已收到举报', icon: 'none' })
    } catch (err) {
      if (err instanceof Error) {
        Taro.showToast({ title: err.message, icon: 'none' })
      }
    }
  }

  if (loading) {
    return (
      <View className='detail detail--center'>
        <Text className='detail__hint'>正在拆开信封…</Text>
      </View>
    )
  }

  if (error || !detail) {
    return (
      <View className='detail detail--center'>
        <Text className='detail__hint'>{error || '这封信已经不在了'}</Text>
        <View className='detail__back' onClick={() => Taro.navigateBack()}>
          <Text className='detail__back-text'>回到信箱墙</Text>
        </View>
      </View>
    )
  }

  const { letter, replies } = detail

  return (
    <View className='detail'>
      <View className='letter-sheet'>
        <View className='letter-sheet__top'>
          <Text className='letter-sheet__nickname'>{letter.nickname}</Text>
          <View className={`mood-tag mood-tag--${letter.mood}`}>
            <Text className='mood-tag__text'>{MOOD_LABEL[letter.mood] || '心情'}</Text>
          </View>
        </View>
        <Text className='letter-sheet__time'>{formatTime(letter.createdAt)}</Text>
        <Text className='letter-sheet__content'>{letter.content}</Text>
        <View className='letter-sheet__actions'>
          <View className={letter.liked ? 'letter-sheet__like letter-sheet__like--on' : 'letter-sheet__like'} onClick={handleLike}>
            <Text className='letter-sheet__like-text'>{letter.liked ? '已收下' : '收下这封信'} · {letter.likeCount}</Text>
          </View>
          <Text className='letter-sheet__report' onClick={handleReport}>举报</Text>
        </View>
      </View>

      <View className='replies'>
        <Text className='replies__title'>{replies.length > 0 ? `${replies.length} 封回信` : '还没有人回信'}</Text>
        {replies.map(reply => (
          <View key={reply.id} className='reply'>
            <View className='reply__top'>
              <Text className='reply__nickname'>{reply.nickname}</Text>
              <Text className='reply__time'>{formatTime(reply.createdAt)}</Text>
            </View>
            <Text className='reply__content'>{reply.content}</Text>
          </View>
        ))}
      </View>

      <View className='reply-bar'>
        <Input
          className='reply-bar__input'
          value={replyText}
          placeholder='写一句回信给他'
          placeholderClass='reply-bar__placeholder'
          maxlength={200}
          confirmType='send'
          onInput={event => setReplyText(event.detail.value)}
          onConfirm={handleReply}
        />
        <View className={sending ? 'reply-bar__send reply-bar__send--busy' : 'reply-bar__send'} onClick={handleReply}>
          <Text className='reply-bar__send-text'>寄出</Text>
        </View>
      </View>
    </View>
  )
}
