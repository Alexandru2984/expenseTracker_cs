import { AxiosError } from 'axios'

/** Lets the interface talk to the demo server exactly as it talks to the API, without the network. */
export const demoAdapter = handle => async config => {
  const { status, data } = handle(config.method.toUpperCase(), config.url, config.params, typeof config.data === 'string' ? JSON.parse(config.data) : undefined)
  const blob = config.responseType === 'blob' && status === 200
  // A copy, so a view can never change what the server remembers.
  const response = { data: blob ? new Blob([data], { type: 'text/csv;charset=utf-8' }) : structuredClone(data), status, statusText: '', headers: {}, config, request: null }
  if (status >= 400) throw new AxiosError(data.title, AxiosError.ERR_BAD_REQUEST, config, null, response)
  return response
}
